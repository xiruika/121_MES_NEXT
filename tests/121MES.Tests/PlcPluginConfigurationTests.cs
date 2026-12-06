using System.Text.Json;
using Mes121.DevicePlugin.Plc;
using PLC;
using Xunit;

namespace Mes121.Tests;

public sealed class PlcPluginConfigurationTests
{
    [Fact]
    public void ConfigurationCreation_BuildsEnabledTwoPortConfiguration()
    {
        var configuration = CreateFullConfiguration();

        configuration.Validate();
        var signalPort = GetSignalPort(configuration);
        var mesPort = GetMesPort(configuration);

        Assert.True(configuration.IsEnabled);
        Assert.Equal(
            PlcPortKind.Signal,
            signalPort.PortOptions.Kind);
        Assert.Equal(
            PlcPortKind.Mes,
            mesPort.PortOptions.Kind);
    }

    [Fact]
    public void FullConfiguration_ContainsExpectedInstanceCounts()
    {
        var configuration = CreateFullConfiguration();
        var signalPort = GetSignalPort(configuration);
        var mesPort = GetMesPort(configuration);

        Assert.Equal(18, signalPort.ScanSignals.Count);
        Assert.Equal(8, signalPort.CompInstalls.Count);
        Assert.Equal(6, mesPort.ReadMDatas.Count);
        Assert.Equal(30, CountSignalInstances(configuration));
        Assert.Equal(8, CountMesInstances(configuration));
        Assert.Equal(
            38,
            CountSignalInstances(configuration)
                + CountMesInstances(configuration));
    }

    [Fact]
    public void FullConfiguration_HasUniqueStableKeys()
    {
        var configuration = CreateFullConfiguration();
        var keys = GetUnitKeys(configuration).ToArray();

        configuration.Validate();

        Assert.Equal(38, keys.Length);
        Assert.Equal(
            keys.Length,
            keys.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            "signal.02.scanSignal",
            PlcCommunicationUnitKey.FromOrder(
                PlcPortKind.Signal,
                2,
                "scanSignal"));
    }

    [Fact]
    public void Validate_RejectsDuplicateScanSignalKeys()
    {
        var configuration = CreateFullConfiguration();
        var signalPort = GetSignalPort(configuration);
        var duplicateKey =
            signalPort.ScanSignals[0].Key;
        signalPort.ScanSignals[1] =
            new ComUnit_ScanSignalOptions
            {
                Key = duplicateKey,
                Name = "重复 Key"
            };

        var exception = Assert.Throws<ArgumentException>(
            configuration.Validate);

        Assert.Contains("Key 重复", exception.Message);
    }

    [Fact]
    public void Validate_RejectsDuplicateKeysAcrossPorts()
    {
        var configuration = CreateFullConfiguration();
        var signalPort = GetSignalPort(configuration);
        var mesPort = GetMesPort(configuration);
        var duplicateKey =
            signalPort.HeartBeat.Key;
        mesPort.ReadMDatas[0] =
            new ComUnit_ReadMDataOptions
            {
                Key = duplicateKey,
                Name = "跨端口重复 Key"
            };

        var exception = Assert.Throws<ArgumentException>(
            configuration.Validate);

        Assert.Contains("Key 重复", exception.Message);
    }

    [Fact]
    public void Serialization_WritesFullConfigurationAndAddressMetadata()
    {
        var configuration = CreateFullConfiguration();

        var json = PlcConfigurationJson.Serialize(configuration);

        Assert.Contains("\"SignalPort\"", json);
        Assert.Contains("\"MesPort\"", json);
        Assert.Contains("\"ScanSignals\"", json);
        Assert.Contains("\"CompInstalls\"", json);
        Assert.Contains("\"ReadMDatas\"", json);
        Assert.Contains("\"AddrLabel\"", json);
        Assert.Contains("\"StorageType\"", json);
        Assert.Contains("\"DataType\"", json);
        Assert.Contains("\"AddressType\"", json);
        Assert.Contains("\"LabelIndex\"", json);
        Assert.Contains("\"LabelLength\"", json);
        Assert.Contains("\"LabelList\"", json);
        Assert.DoesNotContain("\"MachineNoProvider\"", json);
    }

    [Fact]
    public void Deserialization_RestoresAllThirtyEightInstances()
    {
        var configuration = CreateFullConfiguration();
        var json = PlcConfigurationJson.Serialize(configuration);

        var restored = PlcConfigurationJson.Deserialize(json);
        var signalPort = GetSignalPort(restored);
        var mesPort = GetMesPort(restored);

        Assert.True(restored.IsEnabled);
        Assert.Equal(18, signalPort.ScanSignals.Count);
        Assert.Equal(8, signalPort.CompInstalls.Count);
        Assert.Equal(6, mesPort.ReadMDatas.Count);
        Assert.Equal(38, GetUnitKeys(restored).Distinct().Count());
        Assert.Equal(
            TimeSpan.FromMilliseconds(250),
            signalPort.PortOptions.PollInterval);
        Assert.Equal(
            "192.0.2.10",
            signalPort.PortOptions.Connection.RemoteIp);
        Assert.Null(
            mesPort.ReadMDatas[0].MachineNoProvider);
    }

    [Fact]
    public void AddrInfoRoundTrip_PreservesEveryProtocolField()
    {
        var address = new AddrInfo_OMRON_EIP
        {
            AddrLabel = "TEST.GROUP",
            SplitChar = ',',
            StorageType = Param_OMRON_EIP.EStorageType.CHAR,
            DataType = Param_OMRON_EIP.EDataType.STRING,
            AddressType = 2,
            LabelIndex = 1,
            LabelLength = 3,
            LabelList =
            [
                ["TEST.STRING[1]", "TEST.STRING[2]"],
                ["TEST.STRING[3]"]
            ]
        };
        var serializerOptions =
            PlcConfigurationJson.CreateSerializerOptions();

        var json = JsonSerializer.Serialize<AddrInfo>(
            address,
            serializerOptions);
        var restored = JsonSerializer.Deserialize<AddrInfo>(
            json,
            serializerOptions);

        var restoredAddress =
            Assert.IsType<AddrInfo_OMRON_EIP>(restored);
        Assert.Equal(address.AddrLabel, restoredAddress.AddrLabel);
        Assert.Equal(address.SplitChar, restoredAddress.SplitChar);
        Assert.Equal(
            address.StorageType,
            restoredAddress.StorageType);
        Assert.Equal(address.DataType, restoredAddress.DataType);
        Assert.Equal(
            address.AddressType,
            restoredAddress.AddressType);
        Assert.Equal(
            address.LabelIndex,
            restoredAddress.LabelIndex);
        Assert.Equal(
            address.LabelLength,
            restoredAddress.LabelLength);
        Assert.Equal(2, restoredAddress.LabelList.Count);
        Assert.Equal(
            ["TEST.STRING[1]", "TEST.STRING[2]"],
            restoredAddress.LabelList[0]);
        Assert.Equal(
            ["TEST.STRING[3]"],
            restoredAddress.LabelList[1]);

        var emptyAddressJson = JsonSerializer.Serialize<AddrInfo>(
            CreateEmptyAddress(),
            serializerOptions);
        var restoredEmptyAddress =
            Assert.IsType<AddrInfo_OMRON_EIP>(
                JsonSerializer.Deserialize<AddrInfo>(
                    emptyAddressJson,
                    serializerOptions));
        Assert.Equal(
            string.Empty,
            restoredEmptyAddress.AddrLabel);
        Assert.Equal(0, restoredEmptyAddress.AddressType);
        Assert.Empty(restoredEmptyAddress.LabelList);
        Assert.Throws<ArgumentException>(
            () => PlcAddrInfoConfiguration.FromAddrInfo(
                new AddrInfo
                {
                    AddrLabel = "BASE.ONLY"
                }));
    }

    [Fact]
    public void EmptyConfiguration_IsValidOnlyWhenPluginIsDisabled()
    {
        var disabledConfiguration = new PlcPluginOptions
        {
            IsEnabled = false
        };

        disabledConfiguration.Validate();
        var json = PlcConfigurationJson.Serialize(
            disabledConfiguration);
        var restored =
            PlcConfigurationJson.Deserialize(json);

        Assert.False(restored.IsEnabled);
        Assert.Null(restored.SignalPort);
        Assert.Null(restored.MesPort);
        Assert.Throws<ArgumentException>(
            () => new PlcPluginOptions().Validate());
    }

    internal static PlcPluginOptions CreateFullConfiguration(
        bool heartbeatEnabled = true)
    {
        return new PlcPluginOptions
        {
            IsEnabled = true,
            SignalPort = new PlcSignalPortOptions
            {
                PortOptions = CreatePortOptions(PlcPortKind.Signal),
                HeartBeat = new ComUnit_HeartBeatOptions
                {
                    Key = PlcCommunicationUnitKey.FromOrder(
                        PlcPortKind.Signal,
                        0,
                        "heartBeat"),
                    Name = "心跳信号",
                    IsEnabled = heartbeatEnabled,
                    Address_Send = CreateAddress(
                        "TEST.HEARTBEAT"),
                    CycleTime = 250
                },
                AcqSignal = new ComUnit_AcqSignalOptions
                {
                    Key = PlcCommunicationUnitKey.FromOrder(
                        PlcPortKind.Signal,
                        1,
                        "acqSignal"),
                    Name = "信号读取",
                    IsEnabled = true,
                    Address_Acq = CreateAddress("TEST.ACQ.TRIGGER"),
                    Address_Result =
                        CreateAddress("TEST.ACQ.RESULT"),
                    Address_Data =
                        CreateTextAddress("TEST.ACQ.DATA"),
                    IsReset = true,
                    DeviceID = 2,
                    OrderID = 0,
                    DataLength = 0,
                    IsSendResult = true,
                    IsSendData = true
                },
                ScanSignals = CreateScanSignals(),
                LimitVerify = new ComUnit_LimitVerifyOptions
                {
                    Key = PlcCommunicationUnitKey.FromOrder(
                        PlcPortKind.Signal,
                        20,
                        "limitVerify"),
                    Name = "权限校验",
                    IsEnabled = true,
                    Address_Verify =
                        CreateEmptyAddress(),
                    Address_Logout =
                        CreateEmptyAddress(),
                    Address_UserID =
                        CreateTextAddress("TEST.LIMIT.USER"),
                    Address_Result =
                        CreateAddress("TEST.LIMIT.RESULT"),
                    Address_Limit =
                        CreateAddress("TEST.LIMIT.LEVEL"),
                    Address_UserName =
                        CreateTextAddress("TEST.LIMIT.NAME"),
                    ID_MaxLength = 20,
                    IsSendResult = false,
                    IsSendLimit = false,
                    IsSendUserName = true
                },
                CompInstalls = CreateCompInstalls(),
                ObtainProcPar = new ComUnit_ObtainProcParOptions
                {
                    Key = PlcCommunicationUnitKey.FromOrder(
                        PlcPortKind.Signal,
                        29,
                        "obtainProcPar"),
                    Name = "设备参数下发",
                    IsEnabled = true,
                    Address_ObtainPar =
                        CreateCompositeAddress(
                            "TEST.OBTAIN",
                            [["TEST.PARAM[0]", "TEST.PARAM[1]"]],
                            addressType: 0),
                }
            },
            MesPort = new PlcMesPortOptions
            {
                PortOptions = CreatePortOptions(PlcPortKind.Mes),
                ReadMDatas = CreateReadMDatas(),
                CodeReplace = CreateCodeReplace(),
                EquipState = new ComUnit_EquipStateOptions
                {
                    Key = PlcCommunicationUnitKey.FromOrder(
                        PlcPortKind.Mes,
                        7,
                        "equipState"),
                    Name = "设备状态读取",
                    IsEnabled = true,
                    Addr_EquipState =
                        CreateAddress("TEST.EQUIP.STATE")
                }
            }
        };
    }

    private static PlcPortOptions CreatePortOptions(
        PlcPortKind kind)
        => new()
        {
            Name = kind == PlcPortKind.Signal
                ? "Com_Signal"
                : "Com_Mes",
            Kind = kind,
            Connection = new PlcConnectionSettings
            {
                PlcType = PlcProtocol.OmronEip,
                RemoteIp = "192.0.2.10",
                RemotePort = 44818,
                LocalIp = "192.0.2.20",
                LocalPort = 8000,
                IsBindLocal = false,
                PingNum = 3,
                PingTimeout = 3000
            },
            PollInterval = TimeSpan.FromMilliseconds(250)
        };

    private static List<ComUnit_ScanSignalOptions>
        CreateScanSignals()
        => Enumerable.Range(0, 18)
            .Select(index => new ComUnit_ScanSignalOptions
            {
                Key = PlcCommunicationUnitKey.FromOrder(
                    PlcPortKind.Signal,
                    index + 2,
                    "scanSignal"),
                Name = $"扫码信号 {index + 1}",
                IsEnabled = true,
                Address_Acq = CreateAddress(
                    $"TEST.SCAN[{index}].ACQ"),
                Address_Unload = CreateAddress(
                    $"TEST.SCAN[{index}].UNLOAD"),
                Address_UnloadCode = CreateTextAddress(
                    $"TEST.SCAN[{index}].UNLOAD.CODE"),
                Address_UnloadQty = CreateAddress(
                    $"TEST.SCAN[{index}].UNLOAD.QTY"),
                Address_Result = CreateAddress(
                    $"TEST.SCAN[{index}].RESULT"),
                Address_Data = CreateTextAddress(
                    $"TEST.SCAN[{index}].DATA"),
                Address_Qty = CreateAddress(
                    $"TEST.SCAN[{index}].QTY"),
                Address_UnloadResult = CreateAddress(
                    $"TEST.SCAN[{index}].UNLOAD.RESULT"),
                IsReset = true,
                FoolProofTime = 5000,
                DeviceID = 0,
                ScanType = EScanType.None,
                CodeLength = 18,
                IsSendResult = true,
                IsSendData = true,
                IsSendQty = true,
                IsSendUnloadResult = true
            })
            .ToList();

    private static List<ComUnit_CompInstallOptions>
        CreateCompInstalls()
        => Enumerable.Range(0, 8)
            .Select(index => new ComUnit_CompInstallOptions
            {
                Key = PlcCommunicationUnitKey.FromOrder(
                    PlcPortKind.Signal,
                    index + 21,
                    "compInstall"),
                Name = $"零部件上机 {index + 1}",
                IsEnabled = true,
                Address_Acq = CreateAddress(
                    $"TEST.COMP[{index}].ACQ"),
                Address_Install = CreateAddress(
                    $"TEST.COMP[{index}].INSTALL"),
                Address_ComponentCode = CreateTextAddress(
                    $"TEST.COMP[{index}].CODE"),
                Address_Removal = CreateAddress(
                    $"TEST.COMP[{index}].REMOVAL"),
                Address_RemovalCode = CreateTextAddress(
                    $"TEST.COMP[{index}].REMOVAL.CODE"),
                Address_RemovalState = CreateAddress(
                    $"TEST.COMP[{index}].REMOVAL.STATE"),
                Address_RemovalQty = CreateAddress(
                    $"TEST.COMP[{index}].REMOVAL.QTY"),
                Address_InstallResult = CreateAddress(
                    $"TEST.COMP[{index}].INSTALL.RESULT"),
                Address_Data = CreateTextAddress(
                    $"TEST.COMP[{index}].DATA"),
                Address_MaxQty = CreateAddress(
                    $"TEST.COMP[{index}].MAX"),
                Address_AlertQty = CreateAddress(
                    $"TEST.COMP[{index}].ALERT"),
                Address_UsedQty = CreateAddress(
                    $"TEST.COMP[{index}].USED"),
                Address_RemovalResult = CreateAddress(
                    $"TEST.COMP[{index}].REMOVAL.RESULT"),
                IsReset = true,
                FoolProofTime = 5000,
                DeviceID = 0,
                ScanType = EScanType.AnoTabCut,
                CodeLength = 5,
                IsSendInstallResult = true,
                IsSendCode = true,
                IsSendQty = true,
                IsSendRemovalResult = true,
                IsToolingUsageEnabled = true,
                UploadToolUsageTimeSpan = 3600
            })
            .ToList();

    private static List<ComUnit_ReadMDataOptions>
        CreateReadMDatas()
        => Enumerable.Range(0, 6)
            .Select(index => new ComUnit_ReadMDataOptions
            {
                Key = PlcCommunicationUnitKey.FromOrder(
                    PlcPortKind.Mes,
                    index,
                    "readMData"),
                Name = $"MES 数据读取 {index + 1}",
                IsEnabled = true,
                Addr_TriggerReadData = CreateAddress(
                    $"TEST.MES[{index}].TRIGGER"),
                Addr_ReadIntData =
                    index == 0
                        ? CreateCompositeAddress(
                            $"TEST.MES[{index}].INT",
                            [
                                [
                                    $"TEST.MES[{index}].INT[1]",
                                    $"TEST.MES[{index}].INT[2]"
                                ],
                                [$"TEST.MES[{index}].INT[3]"]
                            ],
                            Param_OMRON_EIP.EStorageType.VALUE,
                            Param_OMRON_EIP.EDataType.DINT,
                            labelIndex: 1,
                            labelLength: 3)
                        : CreateCompositeAddress(
                            $"TEST.MES[{index}].INT",
                            [[$"TEST.MES[{index}].INT[1]"]],
                            Param_OMRON_EIP.EStorageType.VALUE,
                            Param_OMRON_EIP.EDataType.DINT,
                            labelIndex: 1,
                            labelLength: 1),
                Addr_ReadStrData = CreateCompositeAddress(
                    $"TEST.MES[{index}].STRING",
                    [[$"TEST.MES[{index}].STRING[0]"]],
                    Param_OMRON_EIP.EStorageType.CHAR,
                    Param_OMRON_EIP.EDataType.STRING,
                    labelIndex: 0,
                    labelLength: 1),
                DataType = EMDataType.Coil,
                IsReset = true,
                MachineNo = "TEST-MACHINE",
                MachineNoProvider = () => "RUNTIME-ONLY"
            })
            .ToList();

    private static ComUnit_CodeReplaceOptions CreateCodeReplace()
        => new()
        {
            Key = PlcCommunicationUnitKey.FromOrder(
                PlcPortKind.Mes,
                6,
                "codeReplace"),
            Name = "电芯码读取替换",
            IsEnabled = true,
            Addr_TriggerReadData =
                CreateAddress("TEST.CODE.TRIGGER"),
            Addr_ReadCodeData =
                CreateTextAddress("TEST.CODE.BATTERY"),
            Addr_ReadNumData =
                CreateTextAddress("TEST.CODE.NUMBER"),
            Addr_CodeScanTime =
                CreateTextAddress("TEST.CODE.SCAN.TIME"),
            Addr_MaterialCode =
                CreateCompositeAddress(
                    "TEST.CODE.MATERIAL",
                    [["TEST.CODE.MATERIAL[1]"]],
                    Param_OMRON_EIP.EStorageType.CHAR,
                    Param_OMRON_EIP.EDataType.STRING),
            Addr_MaterialUseQty =
                CreateCompositeAddress(
                    "TEST.CODE.USED",
                    [["TEST.CODE.USED[1]"]],
                    Param_OMRON_EIP.EStorageType.VALUE,
                    Param_OMRON_EIP.EDataType.DINT),
            Addr_MaterialUseUp =
                CreateCompositeAddress(
                    "TEST.CODE.USE.UP",
                    [["TEST.CODE.USE.UP[1]"]],
                    Param_OMRON_EIP.EStorageType.VALUE,
                    Param_OMRON_EIP.EDataType.DINT),
            Addr_BatteryNGType =
                CreateAddress("TEST.CODE.NG"),
            Addr_ReadFinish =
                CreateAddress("TEST.CODE.FINISH"),
            IsReset = true
        };

    private static AddrInfo_OMRON_EIP CreateAddress(
        string label)
        => new()
        {
            AddrLabel = label,
            SplitChar = ',',
            StorageType = Param_OMRON_EIP.EStorageType.VALUE,
            DataType = Param_OMRON_EIP.EDataType.DINT,
            AddressType = 1,
            LabelIndex = 0,
            LabelLength = 1,
            LabelList = [[label]]
        };

    private static AddrInfo_OMRON_EIP CreateTextAddress(
        string label)
        => new()
        {
            AddrLabel = label,
            SplitChar = ',',
            StorageType = Param_OMRON_EIP.EStorageType.CHAR,
            DataType = Param_OMRON_EIP.EDataType.STRING,
            AddressType = 1,
            LabelIndex = 0,
            LabelLength = 1,
            LabelList = [[label]]
        };

    private static AddrInfo_OMRON_EIP CreateEmptyAddress()
        => new()
        {
            AddrLabel = string.Empty,
            SplitChar = ',',
            StorageType = Param_OMRON_EIP.EStorageType.VALUE,
            DataType = Param_OMRON_EIP.EDataType.DINT,
            AddressType = 0,
            LabelIndex = 0,
            LabelLength = 1,
            LabelList = []
        };

    private static AddrInfo_OMRON_EIP CreateCompositeAddress(
        string label,
        List<string[]> groups,
        Param_OMRON_EIP.EStorageType storageType
            = Param_OMRON_EIP.EStorageType.VALUE,
        Param_OMRON_EIP.EDataType dataType
            = Param_OMRON_EIP.EDataType.DINT,
        int addressType = 2,
        int labelIndex = 0,
        int labelLength = 1)
        => new()
        {
            AddrLabel = label,
            SplitChar = ',',
            StorageType = storageType,
            DataType = dataType,
            AddressType = addressType,
            LabelIndex = labelIndex,
            LabelLength = labelLength,
            LabelList = groups
        };

    private static int CountSignalInstances(
        PlcPluginOptions configuration)
    {
        var signalPort = GetSignalPort(configuration);
        return 1
            + 1
            + signalPort.ScanSignals.Count
            + 1
            + signalPort.CompInstalls.Count
            + 1;
    }

    private static int CountMesInstances(
        PlcPluginOptions configuration)
        => GetMesPort(configuration).ReadMDatas.Count + 2;

    private static PlcSignalPortOptions GetSignalPort(
        PlcPluginOptions configuration)
        => configuration.SignalPort
            ?? throw new InvalidOperationException(
                "SignalPort 未配置。");

    private static PlcMesPortOptions GetMesPort(
        PlcPluginOptions configuration)
        => configuration.MesPort
            ?? throw new InvalidOperationException(
                "MesPort 未配置。");

    private static IEnumerable<string> GetUnitKeys(
        PlcPluginOptions configuration)
    {
        var signalPort = GetSignalPort(configuration);
        var mesPort = GetMesPort(configuration);
        yield return signalPort.HeartBeat.Key;
        yield return signalPort.AcqSignal.Key;
        foreach (var item in signalPort.ScanSignals)
        {
            yield return item.Key;
        }

        yield return signalPort.LimitVerify.Key;
        foreach (var item in signalPort.CompInstalls)
        {
            yield return item.Key;
        }

        yield return signalPort.ObtainProcPar.Key;
        foreach (var item in mesPort.ReadMDatas)
        {
            yield return item.Key;
        }

        yield return mesPort.CodeReplace.Key;
        yield return mesPort.EquipState.Key;
    }
}

using Mes121.DevicePlugin.Plc;
using PLC;

namespace Mes121.Tests;

internal sealed record LegacyScanSignalSnapshot(
    int Order,
    string Name,
    EScanType ScanType,
    int DeviceID,
    int CodeLength,
    string Address_Acq,
    string? Address_Unload,
    string? Address_UnloadCode,
    string? Address_UnloadQty,
    string Address_Result,
    string Address_Data,
    string? Address_Qty,
    string? Address_UnloadResult);

internal sealed record LegacyReadMDataSnapshot(
    int Order,
    string Name,
    EMDataType DataType,
    string Address_TriggerReadData,
    string Address_ReadIntData,
    IReadOnlyList<string[]> IntDataGroups,
    int IntLabelIndex,
    int IntLabelLength,
    string Address_ReadStrData,
    IReadOnlyList<string> StringDataLabels,
    int StringLabelLength);

internal static partial class LegacyPlcConfigurationSnapshot
{
    public static IReadOnlyList<LegacyScanSignalSnapshot>
        ScanSignalInstances { get; } =
    [
        new(2, "负极料卷1扫码信号", EScanType.CatCoil, 0, 18,
            "AMQ_MES[0]", "AMQ_MES[5]", "AMQ_MESCode[5]", "AMQ_MES[6]",
            "AMQ_MES[100]", "AMQ_MESCode[50]", "AMQ_MES[101]", "AMQ_MES[105]"),
        new(3, "负极料卷2扫码信号", EScanType.CatCoil2, 0, 18,
            "AMQ_MES[10]", "AMQ_MES[15]", "AMQ_MESCode[6]", "AMQ_MES[16]",
            "AMQ_MES[110]", "AMQ_MESCode[51]", "AMQ_MES[111]", "AMQ_MES[115]"),
        new(4, "负极工单扫码信号", EScanType.CatOrder, 0, 5,
            "AMQ_MES[40]", null, null, null,
            "AMQ_MES[140]", "AMQ_MESCode[54]", null, null),
        new(5, "正极料卷1扫码信号", EScanType.AnoCoil, 0, 18,
            "BMQ_MES[0]", "BMQ_MES[5]", "BMQ_MESCode[5]", "BMQ_MES[6]",
            "BMQ_MES[100]", "BMQ_MESCode[50]", "BMQ_MES[101]", "BMQ_MES[105]"),
        new(6, "正极料卷2扫码信号", EScanType.AnoCoil2, 0, 18,
            "BMQ_MES[10]", "BMQ_MES[15]", "BMQ_MESCode[6]", "BMQ_MES[16]",
            "BMQ_MES[110]", "BMQ_MESCode[51]", "BMQ_MES[111]", "BMQ_MES[115]"),
        new(7, "正极工单扫码信号", EScanType.AnoOrder, 0, 5,
            "BMQ_MES[40]", null, null, null,
            "BMQ_MES[140]", "BMQ_MESCode[54]", null, null),
        new(8, "C隔膜1扫码信号", EScanType.C_Sepa, 1, 15,
            "CDP_MES[0]", "CDP_MES[5]", "CDP_MESCode[5]", "CDP_MES[6]",
            "CDP_MES[100]", "CDP_MESCode[50]", "CDP_MES[101]", "CDP_MES[105]"),
        new(9, "C隔膜2扫码信号", EScanType.C_Sepa2, 1, 15,
            "CDP_MES[10]", "CDP_MES[15]", "CDP_MESCode[6]", "CDP_MES[16]",
            "CDP_MES[110]", "CDP_MESCode[51]", "CDP_MES[111]", "CDP_MES[115]"),
        new(10, "C蓝胶1扫码信号", EScanType.C_Tape, 1, 26,
            "CDP_MES[20]", "CDP_MES[25]", "CDP_MESCode[7]", "CDP_MES[26]",
            "CDP_MES[120]", "CDP_MESCode[52]", "CDP_MES[121]", "CDP_MES[125]"),
        new(11, "C蓝胶2扫码信号", EScanType.C_Tape2, 1, 26,
            "CDP_MES[30]", "CDP_MES[35]", "CDP_MESCode[8]", "CDP_MES[36]",
            "CDP_MES[130]", "CDP_MESCode[53]", "CDP_MES[131]", "CDP_MES[135]"),
        new(12, "D隔膜1扫码信号", EScanType.D_Sepa, 1, 15,
            "DDP_MES[0]", "DDP_MES[5]", "DDP_MESCode[5]", "DDP_MES[6]",
            "DDP_MES[100]", "DDP_MESCode[50]", "DDP_MES[101]", "DDP_MES[105]"),
        new(13, "D隔膜2扫码信号", EScanType.D_Sepa2, 1, 15,
            "DDP_MES[10]", "DDP_MES[15]", "DDP_MESCode[6]", "DDP_MES[16]",
            "DDP_MES[110]", "DDP_MESCode[51]", "DDP_MES[111]", "DDP_MES[115]"),
        new(14, "D蓝胶1扫码信号", EScanType.D_Tape, 1, 26,
            "DDP_MES[20]", "DDP_MES[25]", "DDP_MESCode[7]", "DDP_MES[26]",
            "DDP_MES[120]", "DDP_MESCode[52]", "DDP_MES[121]", "DDP_MES[125]"),
        new(15, "D蓝胶2扫码信号", EScanType.D_Tape2, 1, 26,
            "DDP_MES[30]", "DDP_MES[35]", "DDP_MESCode[8]", "DDP_MES[36]",
            "DDP_MES[130]", "DDP_MESCode[53]", "DDP_MES[131]", "DDP_MES[135]"),
        new(16, "E隔膜1扫码信号", EScanType.E_Sepa, 1, 15,
            "EDP_MES[0]", "EDP_MES[5]", "EDP_MESCode[5]", "EDP_MES[6]",
            "EDP_MES[100]", "EDP_MESCode[50]", "EDP_MES[101]", "EDP_MES[105]"),
        new(17, "E隔膜2扫码信号", EScanType.E_Sepa2, 1, 15,
            "EDP_MES[10]", "EDP_MES[15]", "EDP_MESCode[6]", "EDP_MES[16]",
            "EDP_MES[110]", "EDP_MESCode[51]", "EDP_MES[111]", "EDP_MES[115]"),
        new(18, "E蓝胶1扫码信号", EScanType.E_Tape, 1, 26,
            "EDP_MES[20]", "EDP_MES[25]", "EDP_MESCode[7]", "EDP_MES[26]",
            "EDP_MES[120]", "EDP_MESCode[52]", "EDP_MES[121]", "EDP_MES[125]"),
        new(19, "E蓝胶2扫码信号", EScanType.E_Tape2, 1, 26,
            "EDP_MES[30]", "EDP_MES[35]", "EDP_MESCode[8]", "EDP_MES[36]",
            "EDP_MES[130]", "EDP_MESCode[53]", "EDP_MES[131]", "EDP_MES[135]")
    ];

    public static IReadOnlyList<LegacyReadMDataSnapshot>
        ReadMDataInstances { get; } =
    [
        new(0, "正极料卷数据", EMDataType.Coil,
            "BMQ_MESData.D_Data[0]",
            "BMQ_MESData.D_Data",
            [CreateLabels("BMQ_MESData.D_Data", 1, 24)],
            1, 24,
            "BMQ_MESData.S_Data",
            CreateLabels("BMQ_MESData.S_Data", 0, 8),
            8),
        new(1, "负极料卷数据", EMDataType.Coil,
            "AMQ_MESData.D_Data[0]",
            "AMQ_MESData.D_Data",
            [CreateLabels("AMQ_MESData.D_Data", 1, 24)],
            1, 24,
            "AMQ_MESData.S_Data",
            CreateLabels("AMQ_MESData.S_Data", 0, 8),
            8),
        new(2, "C工位电芯数据", EMDataType.Battery,
            "CDP_MESData.D_Data[0]",
            "CDP_MESData.D_Data",
            [
                CreateLabels("CDP_MESData.D_Data", 1, 40),
                CreateLabels("CDP_MESData.D_Data", 41, 22)
            ],
            1, 62,
            "CDP_MESData.S_Data",
            CreateLabels("CDP_MESData.S_Data", 0, 10),
            10),
        new(3, "D工位电芯数据", EMDataType.Battery,
            "DDP_MESData.D_Data[0]",
            "DDP_MESData.D_Data",
            [
                CreateLabels("DDP_MESData.D_Data", 1, 40),
                CreateLabels("DDP_MESData.D_Data", 41, 22)
            ],
            1, 62,
            "DDP_MESData.S_Data",
            CreateLabels("DDP_MESData.S_Data", 0, 10),
            10),
        new(4, "E工位电芯数据", EMDataType.Battery,
            "EDP_MESData.D_Data[0]",
            "EDP_MESData.D_Data",
            [
                CreateLabels("EDP_MESData.D_Data", 1, 40),
                CreateLabels("EDP_MESData.D_Data", 41, 22)
            ],
            1, 62,
            "EDP_MESData.S_Data",
            CreateLabels("EDP_MESData.S_Data", 0, 10),
            10),
        new(5, "整机踢废数据", EMDataType.Exclude,
            "ZJ_MESData_NG.D_Data[0]",
            "ZJ_MESData_NG.D_Data",
            [CreateLabels("ZJ_MESData_NG.D_Data", 1, 4)],
            1, 4,
            "ZJ_MESData_NG.S_Data",
            CreateLabels("ZJ_MESData_NG.S_Data", 0, 5),
            5)
    ];

    public static PlcPluginOptions CreateS0PluginOptions(
        bool heartbeatEnabled = true)
        => new()
        {
            IsEnabled = true,
            SignalPort = CreateS0SignalPortOptions(
                heartbeatEnabled),
            MesPort = CreateS0MesPortOptions()
        };

    public static ComUnit_CompInstallOptions
        CreateCompInstallOptions(
            LegacyCompInstallSnapshot snapshot)
        => new()
        {
            Key = PlcCommunicationUnitKey.FromOrder(
                PlcPortKind.Signal,
                snapshot.Order,
                "compInstall"),
            Name = snapshot.Name,
            IsEnabled = true,
            Address_Acq = CreateAddress(snapshot.Address_Acq),
            Address_Install =
                CreateAddress(snapshot.Address_Install),
            Address_ComponentCode =
                CreateTextAddress(snapshot.Address_ComponentCode),
            Address_Removal =
                CreateAddress(snapshot.Address_Removal),
            Address_RemovalCode =
                CreateTextAddress(snapshot.Address_RemovalCode),
            Address_RemovalState =
                CreateAddress(snapshot.Address_RemovalState),
            Address_RemovalQty =
                CreateAddress(snapshot.Address_RemovalQty),
            Address_InstallResult =
                CreateAddress(snapshot.Address_InstallResult),
            Address_Data =
                CreateTextAddress(snapshot.Address_Data),
            Address_MaxQty =
                CreateAddress(snapshot.Address_MaxQty),
            Address_AlertQty =
                CreateAddress(snapshot.Address_AlertQty),
            Address_UsedQty =
                CreateAddress(snapshot.Address_UsedQty),
            Address_RemovalResult =
                CreateAddress(snapshot.Address_RemovalResult),
            IsReset = true,
            FoolProofTime = CompInstallFoolProofTime,
            DeviceID = snapshot.DeviceID,
            ScanType = snapshot.ScanType,
            CodeLength = CompInstallCodeLength,
            IsSendInstallResult = true,
            IsSendCode = true,
            IsSendQty = true,
            IsSendRemovalResult = true,
            IsToolingUsageEnabled = false,
            UploadToolUsageTimeSpan =
                UploadToolUsageTimeSpan
        };

    public static ComUnit_ScanSignalOptions
        CreateScanSignalOptions(
            LegacyScanSignalSnapshot snapshot)
        => new()
        {
            Key = PlcCommunicationUnitKey.FromOrder(
                PlcPortKind.Signal,
                snapshot.Order,
                "scanSignal"),
            Name = snapshot.Name,
            IsEnabled = true,
            Address_Acq = CreateAddress(snapshot.Address_Acq),
            Address_Unload = CreateOptionalAddress(
                snapshot.Address_Unload),
            Address_UnloadCode = CreateOptionalTextAddress(
                snapshot.Address_UnloadCode),
            Address_UnloadQty = CreateOptionalAddress(
                snapshot.Address_UnloadQty),
            Address_Result =
                CreateAddress(snapshot.Address_Result),
            Address_Data =
                CreateTextAddress(snapshot.Address_Data),
            Address_Qty = CreateOptionalAddress(
                snapshot.Address_Qty),
            Address_UnloadResult = CreateOptionalAddress(
                snapshot.Address_UnloadResult),
            IsReset = true,
            FoolProofTime = 5000,
            DeviceID = snapshot.DeviceID,
            ScanType = snapshot.ScanType,
            CodeLength = snapshot.CodeLength,
            IsSendResult = true,
            IsSendData = true,
            IsSendQty = snapshot.Address_Qty is not null,
            IsSendUnloadResult =
                snapshot.Address_UnloadResult is not null
        };

    public static ComUnit_ReadMDataOptions
        CreateReadMDataOptions(
            LegacyReadMDataSnapshot snapshot)
        => new()
        {
            Key = PlcCommunicationUnitKey.FromOrder(
                PlcPortKind.Mes,
                snapshot.Order,
                "readMData"),
            Name = snapshot.Name,
            IsEnabled = true,
            Addr_TriggerReadData =
                CreateAddress(snapshot.Address_TriggerReadData),
            Addr_ReadIntData = CreateArrayAddress(
                snapshot.Address_ReadIntData,
                snapshot.IntDataGroups,
                Param_OMRON_EIP.EStorageType.VALUE,
                Param_OMRON_EIP.EDataType.DINT,
                snapshot.IntLabelIndex,
                snapshot.IntLabelLength),
            Addr_ReadStrData = CreateArrayAddress(
                snapshot.Address_ReadStrData,
                [snapshot.StringDataLabels.ToArray()],
                Param_OMRON_EIP.EStorageType.CHAR,
                Param_OMRON_EIP.EDataType.STRING,
                labelIndex: 0,
                labelLength: snapshot.StringLabelLength),
            DataType = snapshot.DataType,
            IsReset = true,
            MachineNo = string.Empty
        };

    private static PlcSignalPortOptions
        CreateS0SignalPortOptions(
            bool heartbeatEnabled)
        => new()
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
                Address_Send =
                    CreateAddress("GXL_D.CCD1[29]"),
                CycleTime = 250
            },
            AcqSignal = new ComUnit_AcqSignalOptions
            {
                Key = PlcCommunicationUnitKey.FromOrder(
                    PlcPortKind.Signal,
                    1,
                    "acqSignal"),
                Name = "基恩士扫码枪触发",
                IsEnabled = true,
                Address_Acq =
                    CreateAddress("GXL_D.CCD1[0]"),
                Address_Result =
                    CreateAddress("GXL_D.CCD1[30]"),
                Address_Data =
                    CreateTextAddress("GXL_D.S0"),
                IsReset = true,
                DeviceID = 2,
                OrderID = 0,
                DataLength = 0,
                IsSendResult = true,
                IsSendData = true,
                IsDataProcess = false
            },
            ScanSignals = ScanSignalInstances
                .Select(CreateScanSignalOptions)
                .ToList(),
            LimitVerify = new ComUnit_LimitVerifyOptions
            {
                Key = PlcCommunicationUnitKey.FromOrder(
                    PlcPortKind.Signal,
                    20,
                    "limitVerify"),
                Name = "权限校验",
                IsEnabled = true,
                Address_Verify = CreateEmptyAddress(),
                Address_Logout = CreateEmptyAddress(),
                Address_UserID =
                    CreateTextAddress("ZJ_MESCode[0]"),
                Address_Result =
                    CreateAddress("ZJ_MES[20]"),
                Address_Limit =
                    CreateAddress("ZJ_MES[21]"),
                Address_UserName =
                    CreateTextAddress("ZJ_MESCode[1]"),
                ID_MaxLength = 20,
                IsSendResult = false,
                IsSendLimit = false,
                IsSendUserName = true
            },
            CompInstalls = CompInstallInstances
                .Select(CreateCompInstallOptions)
                .ToList(),
            ObtainProcPar = new ComUnit_ObtainProcParOptions
            {
                Key = PlcCommunicationUnitKey.FromOrder(
                    PlcPortKind.Signal,
                    29,
                    "obtainProcPar"),
                Name = "设备参数下发",
                IsEnabled = true,
                Address_ObtainPar =
                    CreateObtainProcParAddress()
            }
        };

    private static PlcMesPortOptions CreateS0MesPortOptions()
        => new()
        {
            PortOptions = CreatePortOptions(PlcPortKind.Mes),
            ReadMDatas = ReadMDataInstances
                .Select(CreateReadMDataOptions)
                .ToList(),
            CodeReplace = CreateCodeReplaceOptions(
                key: PlcCommunicationUnitKey.FromOrder(
                    PlcPortKind.Mes,
                    6,
                    "codeReplace")),
            EquipState = new ComUnit_EquipStateOptions
            {
                Key = PlcCommunicationUnitKey.FromOrder(
                    PlcPortKind.Mes,
                    7,
                    "equipState"),
                Name = "设备状态读取",
                IsEnabled = true,
                Addr_EquipState =
                    CreateAddress("ZJ_MES_SBZTShangBao[0]")
            }
        };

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
                RemoteIp = "192.168.3.100",
                RemotePort = 44818,
                LocalIp = "192.168.3.161",
                LocalPort = 8000,
                IsBindLocal = false,
                PingNum = 3,
                PingTimeout = 3000
            },
            PollInterval = TimeSpan.FromMilliseconds(250)
        };

    private static AddrInfo_OMRON_EIP CreateArrayAddress(
        string addressLabel,
        IReadOnlyList<string[]> labelGroups,
        Param_OMRON_EIP.EStorageType storageType,
        Param_OMRON_EIP.EDataType dataType,
        int labelIndex,
        int labelLength)
        => new()
        {
            AddrLabel = addressLabel,
            SplitChar = ',',
            StorageType = storageType,
            DataType = dataType,
            AddressType = 2,
            LabelIndex = labelIndex,
            LabelLength = labelLength,
            LabelList = labelGroups
                .Select(group => group.ToArray())
                .ToList()
        };

    private static AddrInfo? CreateOptionalAddress(
        string? label)
        => string.IsNullOrEmpty(label)
            ? CreateEmptyAddress()
            : CreateAddress(label);

    private static AddrInfo? CreateOptionalTextAddress(
        string? label)
        => string.IsNullOrEmpty(label)
            ? CreateEmptyAddress()
            : CreateTextAddress(label);

    private static string[] CreateLabels(
        string prefix,
        int start,
        int count)
        => Enumerable.Range(start, count)
            .Select(index => $"{prefix}[{index}]")
            .ToArray();
}

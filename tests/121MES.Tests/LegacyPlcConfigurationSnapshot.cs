using Mes121.DevicePlugin.Plc;
using PLC;

namespace Mes121.Tests;

internal sealed record LegacyCompInstallSnapshot(
    int Order,
    string Name,
    EScanType ScanType,
    int DeviceID,
    string Address_Acq,
    string Address_Install,
    string Address_ComponentCode,
    string Address_Removal,
    string Address_RemovalCode,
    string Address_RemovalState,
    string Address_RemovalQty,
    string Address_InstallResult,
    string Address_Data,
    string Address_MaxQty,
    string Address_AlertQty,
    string Address_UsedQty,
    string Address_RemovalResult);

internal sealed record LegacyCodeReplaceSnapshot(
    string Address_TriggerReadData,
    string Address_ReadCodeData,
    string Address_ReadNumData,
    string Address_CodeScanTime,
    string Address_MaterialCode,
    string Address_MaterialUseQty,
    string Address_MaterialUseUp,
    string Address_BatteryNGType,
    string Address_ReadFinish);

/// <summary>
/// 来自旧 S0 快照和
/// ComUnit_Com_Signal.dat 的真实实例/地址，仅供模拟 PLC 对拍。
/// </summary>
internal static partial class LegacyPlcConfigurationSnapshot
{
    public const int CompInstallFoolProofTime = 5000;
    public const int CompInstallCodeLength = 5;
    public const double UploadToolUsageTimeSpan = 3600;

    public static IReadOnlyList<LegacyCompInstallSnapshot>
        CompInstallInstances { get; } =
    [
        new(
            21,
            "正极极耳裁切模具上下机",
            EScanType.AnoTabCut,
            0,
            "BMQ_MES[20]",
            "BMQ_MES[21]",
            "S BMQ_MESCode[2]",
            "BMQ_MES[25]",
            "S BMQ_MESCode[7]",
            "BMQ_MES[27]",
            "BMQ_MES[26]",
            "BMQ_MES[120]",
            "S BMQ_MESCode[52]",
            "BMQ_MES[121]",
            "BMQ_MES[122]",
            "BMQ_MES[123]",
            "BMQ_MES[125]"),
        new(
            22,
            "正极极片裁断模具上下机",
            EScanType.AnoElecCut,
            0,
            "BMQ_MES[30]",
            "BMQ_MES[31]",
            "S BMQ_MESCode[3]",
            "BMQ_MES[35]",
            "S BMQ_MESCode[8]",
            "BMQ_MES[37]",
            "BMQ_MES[36]",
            "BMQ_MES[130]",
            "S BMQ_MESCode[53]",
            "BMQ_MES[131]",
            "BMQ_MES[132]",
            "BMQ_MES[133]",
            "BMQ_MES[135]"),
        new(
            23,
            "负极极耳裁切模具上下机",
            EScanType.CatTabCut,
            0,
            "AMQ_MES[20]",
            "AMQ_MES[21]",
            "S AMQ_MESCode[2]",
            "AMQ_MES[25]",
            "S AMQ_MESCode[7]",
            "AMQ_MES[27]",
            "AMQ_MES[26]",
            "AMQ_MES[120]",
            "S AMQ_MESCode[52]",
            "AMQ_MES[121]",
            "AMQ_MES[122]",
            "AMQ_MES[123]",
            "AMQ_MES[125]"),
        new(
            24,
            "负极极片裁断模具上下机",
            EScanType.CatElecCut,
            0,
            "AMQ_MES[30]",
            "AMQ_MES[31]",
            "S AMQ_MESCode[3]",
            "AMQ_MES[35]",
            "S AMQ_MESCode[8]",
            "AMQ_MES[37]",
            "AMQ_MES[36]",
            "AMQ_MES[130]",
            "S AMQ_MESCode[53]",
            "AMQ_MES[131]",
            "AMQ_MES[132]",
            "AMQ_MES[133]",
            "AMQ_MES[135]"),
        new(
            25,
            "C隔膜热切刀上下机",
            EScanType.C_SepaCut,
            1,
            "CDP_MES[40]",
            "CDP_MES[41]",
            "S CDP_MESCode[4]",
            "CDP_MES[45]",
            "S CDP_MESCode[9]",
            "CDP_MES[47]",
            "CDP_MES[46]",
            "CDP_MES[140]",
            "S CDP_MESCode[54]",
            "CDP_MES[141]",
            "CDP_MES[142]",
            "CDP_MES[143]",
            "CDP_MES[145]"),
        new(
            26,
            "D隔膜热切刀上下机",
            EScanType.D_SepaCut,
            1,
            "DDP_MES[40]",
            "DDP_MES[41]",
            "S DDP_MESCode[4]",
            "DDP_MES[45]",
            "S DDP_MESCode[9]",
            "DDP_MES[47]",
            "DDP_MES[46]",
            "DDP_MES[140]",
            "S DDP_MESCode[54]",
            "DDP_MES[141]",
            "DDP_MES[142]",
            "DDP_MES[143]",
            "DDP_MES[145]"),
        new(
            27,
            "E隔膜热切刀上下机",
            EScanType.E_SepaCut,
            1,
            "EDP_MES[40]",
            "EDP_MES[41]",
            "S EDP_MESCode[4]",
            "EDP_MES[45]",
            "S EDP_MESCode[9]",
            "EDP_MES[47]",
            "EDP_MES[46]",
            "EDP_MES[140]",
            "S EDP_MESCode[54]",
            "EDP_MES[141]",
            "EDP_MES[142]",
            "EDP_MES[143]",
            "EDP_MES[145]"),
        new(
            28,
            "二维码切刀上下机",
            EScanType.CodeTapeCut,
            1,
            "EDP_MES[200]",
            "EDP_MES[201]",
            "S EDP_MESCode[40]",
            "EDP_MES[205]",
            "S EDP_MESCode[45]",
            "EDP_MES[207]",
            "EDP_MES[206]",
            "EDP_MES[250]",
            "S EDP_MESCode[90]",
            "EDP_MES[251]",
            "EDP_MES[252]",
            "EDP_MES[253]",
            "EDP_MES[255]")
    ];

    public static IReadOnlyList<string> ObtainProcParLabels { get; } =
    [
        "ZJ_MES_XiaFa[0]",
        "ZJ_MES_XiaFa[3]",
        "ZJ_MES_XiaFa[6]",
        "ZJ_MES_XiaFa[7]",
        "AMQ_MES_XiaFa[0]",
        "AMQ_MES_XiaFa[3]",
        "AMQ_MES_XiaFa[4]",
        "BMQ_MES_XiaFa[0]",
        "BMQ_MES_XiaFa[3]",
        "BMQ_MES_XiaFa[4]"
    ];

    public static LegacyCodeReplaceSnapshot CodeReplace { get; } =
        new(
            "GXL_D.CCD1[4]",
            "GXL_D.S1",
            "GXL_D.S2",
            "GXL_MES_DianXinData.S_Data[8]",
            "GXL_MES_DianXinData.S_Data",
            "GXL_MES_DianXinData.D_Data",
            "GXL_MES_DianXinData.D_Data",
            "GXL_MES_DianXinData.D_Data[14]",
            "GXL_D.CCD1[34]");

    public static AddrInfo_OMRON_EIP CreateAddress(string label)
        => new()
        {
            AddrLabel = label,
            SplitChar = ',',
            StorageType =
                Param_OMRON_EIP.EStorageType.VALUE,
            DataType = Param_OMRON_EIP.EDataType.DINT,
            AddressType = 1,
            LabelIndex = 0,
            LabelLength = 1,
            LabelList = [[label]]
        };

    public static AddrInfo_OMRON_EIP CreateTextAddress(
        string label)
        => new()
        {
            AddrLabel = label,
            SplitChar = ',',
            StorageType =
                Param_OMRON_EIP.EStorageType.CHAR,
            DataType = Param_OMRON_EIP.EDataType.STRING,
            AddressType = 1,
            LabelIndex = 0,
            LabelLength = 1,
            LabelList = [[label]]
        };

    public static AddrInfo_OMRON_EIP CreateEmptyAddress()
        => new()
        {
            AddrLabel = string.Empty,
            SplitChar = ',',
            StorageType =
                Param_OMRON_EIP.EStorageType.VALUE,
            DataType = Param_OMRON_EIP.EDataType.DINT,
            AddressType = 0,
            LabelIndex = 0,
            LabelLength = 1,
            LabelList = []
        };

    public static AddrInfo_OMRON_EIP CreateObtainProcParAddress()
    {
        var labels = ObtainProcParLabels.ToArray();
        return new AddrInfo_OMRON_EIP
        {
            AddrLabel = string.Join(";", labels),
            SplitChar = ',',
            AddressType = 0,
            LabelIndex = 0,
            LabelLength = 1,
            LabelList = new List<string[]>
            {
                labels
            }
        };
    }

    public static ComUnit_CodeReplaceOptions CreateCodeReplaceOptions(
        bool includeExtended = true,
        bool isReset = true,
        string key = "codeReplace.snapshot")
    {
        var snapshot = CodeReplace;
        return new ComUnit_CodeReplaceOptions
        {
            Key = key,
            Name = "电芯码读取替换",
            Addr_TriggerReadData =
                CreateAddress(snapshot.Address_TriggerReadData),
            Addr_ReadCodeData =
                CreateTextAddress(snapshot.Address_ReadCodeData),
            Addr_ReadNumData =
                CreateTextAddress(snapshot.Address_ReadNumData),
            Addr_CodeScanTime = includeExtended
                ? CreateTextAddress(snapshot.Address_CodeScanTime)
                : null,
            Addr_MaterialCode = includeExtended
                ? CreateCompositeAddress(
                    snapshot.Address_MaterialCode,
                    Enumerable.Range(1, 7)
                        .Select(index =>
                            $"GXL_MES_DianXinData.S_Data[{index}]")
                        .ToArray(),
                    addressType: 2,
                    labelIndex: 1,
                    labelLength: 7,
                    storageType:
                        Param_OMRON_EIP.EStorageType.CHAR,
                    dataType:
                        Param_OMRON_EIP.EDataType.STRING)
                : null,
            Addr_MaterialUseQty = includeExtended
                ? CreateCompositeAddress(
                    snapshot.Address_MaterialUseQty,
                    Enumerable.Range(0, 7)
                        .Select(index =>
                            $"GXL_MES_DianXinData.D_Data[{index}]")
                        .ToArray(),
                    addressType: 2,
                    labelIndex: 0,
                    labelLength: 7)
                : null,
            Addr_MaterialUseUp = includeExtended
                ? CreateCompositeAddress(
                    snapshot.Address_MaterialUseUp,
                    Enumerable.Range(7, 7)
                        .Select(index =>
                            $"GXL_MES_DianXinData.D_Data[{index}]")
                        .ToArray(),
                    addressType: 2,
                    labelIndex: 7,
                    labelLength: 7)
                : null,
            Addr_BatteryNGType = includeExtended
                ? CreateAddress(snapshot.Address_BatteryNGType)
                : null,
            Addr_ReadFinish =
                CreateAddress(snapshot.Address_ReadFinish),
            IsReset = isReset
        };
    }

    public static AddrInfo_OMRON_EIP CreateCompositeAddress(
        string addressLabel,
        string[] labels,
        int addressType,
        int labelIndex,
        int labelLength,
        Param_OMRON_EIP.EStorageType storageType
            = Param_OMRON_EIP.EStorageType.VALUE,
        Param_OMRON_EIP.EDataType dataType
            = Param_OMRON_EIP.EDataType.DINT)
        => new()
        {
            AddrLabel = addressLabel,
            SplitChar = ',',
            StorageType = storageType,
            DataType = dataType,
            AddressType = addressType,
            LabelIndex = labelIndex,
            LabelLength = labelLength,
            LabelList = new List<string[]>
            {
                labels
            }
        };
}

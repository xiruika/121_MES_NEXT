using System.Text.Json.Serialization;
using PLC;

namespace Mes121.DevicePlugin.Plc;

public sealed class ComUnit_HeartBeatOptions
{
	public string Key { get; init; } = "heartBeat";

	public string Name { get; init; } = "心跳信号";

	public bool IsEnabled { get; init; } = true;

	public AddrInfo? Address_Send { get; init; }

	public int CycleTime { get; init; } = 250;
}

public sealed class ComUnit_AcqSignalOptions
{
	public string Key { get; init; } = "acqSignal";

	public string Name { get; init; } = "信号读取";

	public bool IsEnabled { get; init; } = true;

	public AddrInfo? Address_Acq { get; init; }

	public bool IsReset { get; init; } = true;

	public int DeviceID { get; init; } = -1;

	public int OrderID { get; init; } = -1;

	public bool IsSendResult { get; init; }

	public AddrInfo? Address_Result { get; init; }

	public int DataLength { get; init; } = -1;

	public bool IsSendData { get; init; }

	public AddrInfo? Address_Data { get; init; }

	public bool IsDataProcess { get; init; }

	public string DataProcessMode { get; init; } = string.Empty;
}

public sealed class ComUnit_ScanSignalOptions
{
	public string Key { get; init; } = "scanSignal";

	public string Name { get; init; } = "扫码信号";

	public bool IsEnabled { get; init; } = true;

	public AddrInfo? Address_Acq { get; init; }

	public AddrInfo? Address_Unload { get; init; }

	public AddrInfo? Address_UnloadCode { get; init; }

	public AddrInfo? Address_UnloadQty { get; init; }

	public bool IsReset { get; init; } = true;

	public int FoolProofTime { get; init; } = 5000;

	public int DeviceID { get; init; } = -1;

	public EScanType ScanType { get; init; } = EScanType.None;

	public int CodeLength { get; init; } = -1;

	public bool IsSendResult { get; init; }

	public AddrInfo? Address_Result { get; init; }

	public bool IsSendData { get; init; }

	public AddrInfo? Address_Data { get; init; }

	public bool IsSendQty { get; init; }

	public AddrInfo? Address_Qty { get; init; }

	public bool IsSendUnloadResult { get; init; }

	public AddrInfo? Address_UnloadResult { get; init; }
}

public sealed class ComUnit_LimitVerifyOptions
{
	public string Key { get; init; } = "limitVerify";

	public string Name { get; init; } = "权限校验";

	public bool IsEnabled { get; init; } = true;

	public AddrInfo? Address_Verify { get; init; }

	public AddrInfo? Address_Logout { get; init; }

	public AddrInfo? Address_UserID { get; init; }

	public int ID_MaxLength { get; init; }

	public bool IsSendResult { get; init; }

	public AddrInfo? Address_Result { get; init; }

	public bool IsSendLimit { get; init; }

	public AddrInfo? Address_Limit { get; init; }

	public bool IsSendUserName { get; init; }

	public AddrInfo? Address_UserName { get; init; }
}

public sealed class ComUnit_EquipStateOptions
{
	public string Key { get; init; } = "equipState";

	public string Name { get; init; } = "设备状态读取";

	public bool IsEnabled { get; init; } = true;

	public AddrInfo? Addr_EquipState { get; init; }

	public int? InitialState { get; init; }
}

public sealed class ComUnit_ReadMDataOptions
{
	public string Key { get; init; } = "readMData";

	public string Name { get; init; } = "MES数据读取";

	public bool IsEnabled { get; init; } = true;

	public AddrInfo? Addr_TriggerReadData { get; init; }

	public AddrInfo? Addr_ReadIntData { get; init; }

	public AddrInfo? Addr_ReadStrData { get; init; }

	public EMDataType DataType { get; init; }

	public bool IsReset { get; init; } = true;

	public string MachineNo { get; init; } = string.Empty;

	[JsonIgnore]
	public Func<string>? MachineNoProvider { get; init; }
}

public sealed class ComUnit_CompInstallOptions
{
	public string Key { get; init; } = "compInstall";

	public string Name { get; init; } = "零部件上机";

	public bool IsEnabled { get; init; } = true;

	public AddrInfo? Address_Acq { get; init; }

	public AddrInfo? Address_Install { get; init; }

	public AddrInfo? Address_ComponentCode { get; init; }

	public AddrInfo? Address_Removal { get; init; }

	public AddrInfo? Address_RemovalCode { get; init; }

	public AddrInfo? Address_RemovalState { get; init; }

	public AddrInfo? Address_RemovalQty { get; init; }

	public bool IsReset { get; init; } = true;

	public int FoolProofTime { get; init; } = 5000;

	public int DeviceID { get; init; } = -1;

	public EScanType ScanType { get; init; } = EScanType.None;

	public int CodeLength { get; init; } = -1;

	public bool IsSendInstallResult { get; init; }

	public AddrInfo? Address_InstallResult { get; init; }

	public bool IsSendCode { get; init; }

	public AddrInfo? Address_Data { get; init; }

	public bool IsSendQty { get; init; }

	public AddrInfo? Address_MaxQty { get; init; }

	public AddrInfo? Address_AlertQty { get; init; }

	public AddrInfo? Address_UsedQty { get; init; }

	public bool IsSendRemovalResult { get; init; }

	public AddrInfo? Address_RemovalResult { get; init; }

	public bool IsToolingUsageEnabled { get; init; }

	public double UploadToolUsageTimeSpan { get; init; } = 60;
}

public sealed class ComUnit_ObtainProcParOptions
{
	public string Key { get; init; } = "obtainProcPar";

	public string Name { get; init; } = "设备参数下发";

	public bool IsEnabled { get; init; } = true;

	public AddrInfo? Address_ObtainPar { get; init; }
}

public sealed class ComUnit_CodeReplaceOptions
{
	public string Key { get; init; } = "codeReplace";

	public string Name { get; init; } = "电芯码读取替换";

	public bool IsEnabled { get; init; } = true;

	public AddrInfo? Addr_TriggerReadData { get; init; }

	public AddrInfo? Addr_ReadCodeData { get; init; }

	public AddrInfo? Addr_ReadNumData { get; init; }

	public AddrInfo? Addr_CodeScanTime { get; init; }

	public AddrInfo? Addr_MaterialCode { get; init; }

	public AddrInfo? Addr_MaterialUseQty { get; init; }

	public AddrInfo? Addr_MaterialUseUp { get; init; }

	public AddrInfo? Addr_BatteryNGType { get; init; }

	public AddrInfo? Addr_ReadFinish { get; init; }

	public bool IsReset { get; init; } = true;
}

public sealed class ComUnit_UnloadReportOptions
{
	public string Key { get; init; } = "unloadReport";

	public string Name { get; init; } = "设备下料";

	public AddrInfo? Address_Unload { get; init; }

	public AddrInfo? Address_Code { get; init; }

	public AddrInfo? Address_Qty { get; init; }

	public AddrInfo? Address_FeedType { get; init; }

	public bool IsResetUnload { get; init; } = true;

	public bool IsSendUnloadResult { get; init; }

	public AddrInfo? Address_UnloadResult { get; init; }
}

public sealed class ComUnit_CompRemovalOptions
{
	public string Key { get; init; } = "compRemoval";

	public string Name { get; init; } = "零部件下机";

	public AddrInfo? Address_Removal { get; init; }

	public AddrInfo? Address_Code { get; init; }

	public AddrInfo? Address_State { get; init; }

	public AddrInfo? Address_FeedType { get; init; }

	public bool IsResetRemoval { get; init; } = true;

	public bool IsSendRemovalResult { get; init; }

	public AddrInfo? Address_RemovalResult { get; init; }
}

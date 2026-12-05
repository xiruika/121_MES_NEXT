using PLC;

namespace Mes121.DevicePlugin.Plc;

public sealed class ComUnit_HeartBeatOptions
{
	public string Key { get; init; } = "heartBeat";

	public string Name { get; init; } = "心跳信号";

	public AddrInfo? Address_Send { get; init; }

	public int CycleTime { get; init; } = 250;
}

public sealed class ComUnit_AcqSignalOptions
{
	public string Key { get; init; } = "acqSignal";

	public string Name { get; init; } = "信号读取";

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

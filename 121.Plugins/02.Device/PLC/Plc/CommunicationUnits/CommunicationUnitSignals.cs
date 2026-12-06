using System;

namespace Mes121.DevicePlugin.Plc;

public sealed record AcqSignalData(
	int DeviceID,
	int OrderID);

public sealed record ScanSignalData(
	DateTime Time,
	bool ValidFlag,
	int DeviceID,
	EScanType ScanType);

public sealed record EquipUnloadData(
	int DataType,
	DateTime Time,
	string Code,
	string Qty,
	EScanType ScanType);

public sealed record LimitVerifyRequestedData(
	string Account,
	DateTimeOffset Time);

public sealed record LimitLogoutRequestedData(
	DateTimeOffset Time);

public sealed record EquipStateChangedData(
	int? PreviousState,
	int State,
	DateTimeOffset Time);

public sealed record InstallCodeReceivedData(
	DateTime Time,
	string InstallCode,
	EScanType ScanType);

public sealed record CodeReplaceReceivedData(
	DateTime Time,
	string BatteryCode,
	string BatteryNum,
	string? CodeScanTime,
	string[]? MaterialCode,
	string[]? MaterialUseQty,
	string[]? MaterialUseUp,
	string? BatteryNGType);

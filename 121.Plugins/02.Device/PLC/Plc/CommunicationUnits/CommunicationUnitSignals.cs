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

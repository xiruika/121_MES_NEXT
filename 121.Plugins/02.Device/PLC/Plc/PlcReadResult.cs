using System;

namespace Mes121.DevicePlugin.Plc;

public sealed record PlcReadResult
{
	public PlcReadResult(bool succeeded, object[]? values = null)
	{
		Succeeded = succeeded;
		Values = values ?? Array.Empty<object>();
	}

	public bool Succeeded { get; }

	public object[] Values { get; }
}

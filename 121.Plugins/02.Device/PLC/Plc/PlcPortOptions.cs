using System;

namespace Mes121.DevicePlugin.Plc;

public sealed class PlcPortOptions
{
	public required string Name { get; init; }

	public PlcPortKind Kind { get; init; }

	public required PlcConnectionSettings Connection { get; init; }

	public TimeSpan PollInterval { get; init; } = PlcLegacyTiming.DefaultPollInterval;

	public void Validate()
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(Name, "Name");
		ArgumentNullException.ThrowIfNull(Connection, "Connection");
		if (!Enum.IsDefined(Kind))
		{
			throw new ArgumentOutOfRangeException("Kind", Kind, "PLC 端口用途无效。");
		}
		if (PollInterval <= TimeSpan.Zero)
		{
			throw new ArgumentOutOfRangeException("PollInterval", "PLC 轮询周期必须大于 0。");
		}
		Connection.Validate();
	}
}

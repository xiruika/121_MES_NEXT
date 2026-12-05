using System;

namespace Mes121.DevicePlugin.Plc;

public sealed class PlcClientMessageEventArgs(int type, int level, string? description, string? source, DateTimeOffset timestamp) : EventArgs
{
	public int Type { get; } = type;

	public int Level { get; } = level;

	public string? Description { get; } = description;

	public string? Source { get; } = source;

	public DateTimeOffset Timestamp { get; } = timestamp;
}

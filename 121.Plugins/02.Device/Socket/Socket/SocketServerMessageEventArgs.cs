using System;

namespace Mes121.DevicePlugin.Socket;

public sealed class SocketServerMessageEventArgs(int type, int level, string? description, string? source, DateTime timestamp) : EventArgs
{
	public int Type { get; } = type;

	public int Level { get; } = level;

	public string? Description { get; } = description;

	public string? Source { get; } = source;

	public DateTime Timestamp { get; } = timestamp;
}

using System;

namespace Mes121.DevicePlugin.Socket;

public sealed class SocketClientConnectionChangedEventArgs(int clientSlot, string remoteEndPoint, bool isConnected, DateTimeOffset timestamp) : EventArgs
{
	public int ClientSlot { get; } = clientSlot;

	public string RemoteEndPoint { get; } = remoteEndPoint;

	public bool IsConnected { get; } = isConnected;

	public DateTimeOffset Timestamp { get; } = timestamp;
}

public sealed class SocketDataReceivedEventArgs(object data, DateTimeOffset timestamp) : EventArgs
{
	public object Data { get; } = data ?? throw new ArgumentNullException("data");

	public DateTimeOffset Timestamp { get; } = timestamp;
}

public sealed class SocketServerMessageEventArgs(int type, int level, string? description, string? source, DateTime timestamp) : EventArgs
{
	public int Type { get; } = type;

	public int Level { get; } = level;

	public string? Description { get; } = description;

	public string? Source { get; } = source;

	public DateTime Timestamp { get; } = timestamp;
}

using System;

namespace Mes121.DevicePlugin.Socket;

public sealed class SocketClientConnectionChangedEventArgs(int clientSlot, string remoteEndPoint, bool isConnected, DateTimeOffset timestamp) : EventArgs
{
	public int ClientSlot { get; } = clientSlot;

	public string RemoteEndPoint { get; } = remoteEndPoint;

	public bool IsConnected { get; } = isConnected;

	public DateTimeOffset Timestamp { get; } = timestamp;
}

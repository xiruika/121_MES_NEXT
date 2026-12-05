using System;

namespace Mes121.DevicePlugin.Socket;

public sealed class SocketDataReceivedEventArgs(object data, DateTimeOffset timestamp) : EventArgs
{
	public object Data { get; } = data ?? throw new ArgumentNullException("data");

	public DateTimeOffset Timestamp { get; } = timestamp;
}

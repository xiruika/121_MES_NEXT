using System;
using MYSocket;

namespace Mes121.DevicePlugin.Socket;

public sealed class LegacySocketDataReceivedEventArgs(SocketTransferDataKit data, DateTimeOffset timestamp) : EventArgs
{
	public SocketTransferDataKit Data { get; } = data ?? throw new ArgumentNullException("data");

	public DateTimeOffset Timestamp { get; } = timestamp;
}

using System;
using System.Net;
using System.Net.Sockets;

namespace Mes121.DevicePlugin.Socket;

public sealed class SocketServerOptions
{
	public string ListenIp { get; init; } = "127.0.0.1";

	public int Port { get; init; } = 8080;

	public int MaxClientNum { get; init; } = 10;

	public TimeSpan ClientStatePollInterval { get; init; } = TimeSpan.FromMilliseconds(100L);

	public bool EnableUnsafeBinaryFormatterSerialization { get; init; } = false;

	public void Validate()
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(ListenIp, "ListenIp");
		if (!IPAddress.TryParse(ListenIp, out IPAddress? address)
			|| address is null
			|| address.AddressFamily != AddressFamily.InterNetwork)
		{
			throw new ArgumentException("Socket 监听地址必须是有效 IPv4 地址。", "ListenIp");
		}
		int port = Port;
		if ((port < 1 || port > 65535) ? true : false)
		{
			throw new ArgumentOutOfRangeException("Port", "Socket 监听端口必须位于 1 到 65535 之间。");
		}
		if (MaxClientNum <= 0)
		{
			throw new ArgumentOutOfRangeException("MaxClientNum", "最大客户端数必须大于 0。");
		}
		if (ClientStatePollInterval <= TimeSpan.Zero)
		{
			throw new ArgumentOutOfRangeException("ClientStatePollInterval", "客户端状态轮询周期必须大于 0。");
		}
	}
}

using System;

namespace Mes121.DevicePlugin.Plc;

public sealed class PlcConnectionSettings
{
	public PlcProtocol PlcType { get; init; } = PlcProtocol.BeckhoffAds;

	public string RemoteIp { get; init; } = "127.0.0.1";

	public int RemotePort { get; init; } = 705;

	public string LocalIp { get; init; } = "127.0.0.1";

	public int LocalPort { get; init; }

	public bool IsBindLocal { get; init; }

	public int PingNum { get; init; } = 3;

	public int PingTimeout { get; init; } = 3000;

	public void Validate()
	{
		if (!Enum.IsDefined(PlcType))
		{
			throw new ArgumentOutOfRangeException("PlcType", PlcType, "PLC 协议类型无效。");
		}
		ArgumentException.ThrowIfNullOrWhiteSpace(RemoteIp, "RemoteIp");
		ArgumentException.ThrowIfNullOrWhiteSpace(LocalIp, "LocalIp");
		ValidatePort(RemotePort, "RemotePort", allowZero: false);
		ValidatePort(LocalPort, "LocalPort", allowZero: true);
		if (PingNum < 0)
		{
			throw new ArgumentOutOfRangeException("PingNum", "Ping 次数不能小于 0。");
		}
		if (PingTimeout <= 0)
		{
			throw new ArgumentOutOfRangeException("PingTimeout", "Ping 超时时间必须大于 0。");
		}
	}

	private static void ValidatePort(int value, string parameterName, bool allowZero)
	{
		int num = ((!allowZero) ? 1 : 0);
		if (value < num || value > 65535)
		{
			throw new ArgumentOutOfRangeException(parameterName, $"端口必须位于 {num} 到 {ushort.MaxValue} 之间。");
		}
	}
}

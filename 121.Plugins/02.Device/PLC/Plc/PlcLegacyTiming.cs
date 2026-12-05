using System;

namespace Mes121.DevicePlugin.Plc;

public static class PlcLegacyTiming
{
	public const int ReconnectLogFrequency = 50;

	public static TimeSpan ReconnectInterval { get; } = TimeSpan.FromMilliseconds(200L);

	public static TimeSpan DefaultPollInterval { get; } = TimeSpan.FromMilliseconds(250L);
}

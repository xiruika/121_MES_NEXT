namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 旧端口通讯行为中必须保持不变的固定节奏。
/// </summary>
public static class PlcLegacyTiming
{
    /// <summary>
    /// 旧项目实施的重连最小间隔。
    /// </summary>
    public static TimeSpan ReconnectInterval { get; } =
        TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// 旧项目每失败多少次记录一条重连失败日志。
    /// </summary>
    public const int ReconnectLogFrequency = 50;

    /// <summary>
    /// 旧 SysParam.ini 的默认通讯循环周期。
    /// </summary>
    public static TimeSpan DefaultPollInterval { get; } =
        TimeSpan.FromMilliseconds(250);
}

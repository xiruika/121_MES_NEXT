namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 保留旧 EthernetStruct 全部连接字段的 PLC 连接配置。
/// </summary>
public sealed class PlcConnectionSettings
{
    /// <summary>
    /// 获取或设置 PLC 协议类型。
    /// </summary>
    public PlcProtocol PlcType { get; init; } = PlcProtocol.BeckhoffAds;

    /// <summary>
    /// 获取或设置远程地址。Beckhoff 下该值为 AMS Net ID。
    /// </summary>
    public string RemoteIp { get; init; } = "127.0.0.1";

    /// <summary>
    /// 获取或设置远程端口。Beckhoff 下对应 AmsPort。
    /// </summary>
    public int RemotePort { get; init; } = 705;

    /// <summary>
    /// 获取或设置本地绑定地址。
    /// </summary>
    public string LocalIp { get; init; } = "127.0.0.1";

    /// <summary>
    /// 获取或设置本地绑定端口。
    /// </summary>
    public int LocalPort { get; init; }

    /// <summary>
    /// 获取或设置是否绑定本地地址。
    /// </summary>
    public bool IsBindLocal { get; init; }

    /// <summary>
    /// 获取或设置 Ping 次数。
    /// </summary>
    public int PingNum { get; init; } = 3;

    /// <summary>
    /// 获取或设置 Ping 超时时间，单位为毫秒。
    /// </summary>
    public int PingTimeout { get; init; } = 3000;

    /// <summary>
    /// 校验会传给旧 PLC 驱动的连接参数。
    /// </summary>
    public void Validate()
    {
        if (!Enum.IsDefined(PlcType))
        {
            throw new ArgumentOutOfRangeException(
                nameof(PlcType),
                PlcType,
                "PLC 协议类型无效。");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(RemoteIp);
        ArgumentException.ThrowIfNullOrWhiteSpace(LocalIp);

        ValidatePort(RemotePort, nameof(RemotePort), allowZero: false);
        ValidatePort(LocalPort, nameof(LocalPort), allowZero: true);

        if (PingNum < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(PingNum),
                "Ping 次数不能小于 0。");
        }

        if (PingTimeout <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(PingTimeout),
                "Ping 超时时间必须大于 0。");
        }
    }

    private static void ValidatePort(
        int value,
        string parameterName,
        bool allowZero)
    {
        var minimum = allowZero ? 0 : 1;
        if (value < minimum || value > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                $"端口必须位于 {minimum} 到 {ushort.MaxValue} 之间。");
        }
    }
}

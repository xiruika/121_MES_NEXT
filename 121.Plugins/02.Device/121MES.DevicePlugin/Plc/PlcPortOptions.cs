namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 定义单个 PLC 端口及其轮询周期。
/// </summary>
public sealed class PlcPortOptions
{
    /// <summary>
    /// 获取或设置端口名称。
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// 获取或设置端口用途。
    /// </summary>
    public PlcPortKind Kind { get; init; }

    /// <summary>
    /// 获取或设置 PLC 连接参数。
    /// </summary>
    public required PlcConnectionSettings Connection { get; init; }

    /// <summary>
    /// 获取或设置通讯循环周期。默认保持旧 SysParam.ini 的 250ms。
    /// </summary>
    public TimeSpan PollInterval { get; init; } =
        PlcLegacyTiming.DefaultPollInterval;

    /// <summary>
    /// 校验端口配置。
    /// </summary>
    public void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Name);
        ArgumentNullException.ThrowIfNull(Connection);

        if (!Enum.IsDefined(Kind))
        {
            throw new ArgumentOutOfRangeException(
                nameof(Kind),
                Kind,
                "PLC 端口用途无效。");
        }

        if (PollInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(PollInterval),
                "PLC 轮询周期必须大于 0。");
        }

        Connection.Validate();
    }
}

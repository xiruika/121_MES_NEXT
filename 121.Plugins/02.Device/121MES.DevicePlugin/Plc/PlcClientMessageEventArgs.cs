namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 表示旧 PLC 客户端通过回调上报的一条消息。
/// </summary>
/// <param name="type">消息类型位标志。</param>
/// <param name="level">消息级别：1 信息、2 报警、3 错误。</param>
/// <param name="description">消息内容。</param>
/// <param name="source">消息来源。</param>
/// <param name="timestamp">消息时间。</param>
public sealed class PlcClientMessageEventArgs(
    int type,
    int level,
    string? description,
    string? source,
    DateTimeOffset timestamp) : EventArgs
{
    /// <summary>获取消息类型位标志。</summary>
    public int Type { get; } = type;

    /// <summary>获取消息级别。</summary>
    public int Level { get; } = level;

    /// <summary>获取消息内容。</summary>
    public string? Description { get; } = description;

    /// <summary>获取消息来源。</summary>
    public string? Source { get; } = source;

    /// <summary>获取消息时间。</summary>
    public DateTimeOffset Timestamp { get; } = timestamp;
}

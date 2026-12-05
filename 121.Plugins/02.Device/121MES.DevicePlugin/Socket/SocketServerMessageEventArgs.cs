namespace Mes121.DevicePlugin.Socket;

/// <summary>
/// 表示旧 Socket 服务端上报的一条消息。
/// </summary>
public sealed class SocketServerMessageEventArgs(
    int type,
    int level,
    string? description,
    string? source,
    DateTime timestamp) : EventArgs
{
    /// <summary>获取消息类型。</summary>
    public int Type { get; } = type;

    /// <summary>获取消息级别：1 信息、2 报警、3 错误。</summary>
    public int Level { get; } = level;

    /// <summary>获取消息描述。</summary>
    public string? Description { get; } = description;

    /// <summary>获取消息来源。</summary>
    public string? Source { get; } = source;

    /// <summary>获取旧服务端生成消息的时间。</summary>
    public DateTime Timestamp { get; } = timestamp;
}

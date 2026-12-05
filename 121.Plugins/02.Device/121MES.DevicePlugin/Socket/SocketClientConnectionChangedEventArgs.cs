namespace Mes121.DevicePlugin.Socket;

/// <summary>
/// 描述旧 Socket 服务端客户端槽位的连接状态变化。
/// </summary>
/// <param name="clientSlot">旧 SocketClient 数组槽位。</param>
/// <param name="remoteEndPoint">远程端点；断开后保留最后已知地址。</param>
/// <param name="isConnected">当前是否连接。</param>
/// <param name="timestamp">状态变化时间。</param>
public sealed class SocketClientConnectionChangedEventArgs(
    int clientSlot,
    string remoteEndPoint,
    bool isConnected,
    DateTimeOffset timestamp) : EventArgs
{
    /// <summary>获取客户端槽位。</summary>
    public int ClientSlot { get; } = clientSlot;

    /// <summary>获取远程端点。</summary>
    public string RemoteEndPoint { get; } = remoteEndPoint;

    /// <summary>获取当前是否连接。</summary>
    public bool IsConnected { get; } = isConnected;

    /// <summary>获取状态变化时间。</summary>
    public DateTimeOffset Timestamp { get; } = timestamp;
}

using MYSocket;

namespace Mes121.DevicePlugin.Socket;

/// <summary>
/// 包装旧 Socket 服务端收到的设备数据包。
/// </summary>
/// <param name="data">旧服务端反序列化后的数据。</param>
/// <param name="timestamp">接收时间。</param>
public sealed class SocketDataReceivedEventArgs(
    SocketTransferDataKit data,
    DateTimeOffset timestamp) : EventArgs
{
    /// <summary>获取旧 Socket 数据包。</summary>
    public SocketTransferDataKit Data { get; } =
        data ?? throw new ArgumentNullException(nameof(data));

    /// <summary>获取接收时间。</summary>
    public DateTimeOffset Timestamp { get; } = timestamp;
}

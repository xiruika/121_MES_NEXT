using System.Net;
using System.Net.Sockets;

namespace Mes121.DevicePlugin.Socket;

/// <summary>
/// 旧 Socket 服务端监听参数。
/// </summary>
public sealed class SocketServerOptions
{
    /// <summary>
    /// 获取或设置监听 IPv4 地址。
    /// </summary>
    public string ListenIp { get; init; } = "127.0.0.1";

    /// <summary>
    /// 获取或设置监听端口。
    /// </summary>
    public int Port { get; init; } = 8080;

    /// <summary>
    /// 获取或设置最大客户端数。旧 MYSocket 默认值为 10。
    /// </summary>
    public int MaxClientNum { get; init; } = 10;

    /// <summary>
    /// 获取或设置客户端连接状态轮询周期。
    /// </summary>
    public TimeSpan ClientStatePollInterval { get; init; } =
        TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// 获取或设置是否允许旧 BinaryFormatter 线格式。
    /// </summary>
    /// <remarks>
    /// .NET 10 默认禁用 BinaryFormatter。关闭此选项时旧 MYSocket
    /// 无法收发业务包，服务端会拒绝启动。
    /// </remarks>
    public bool EnableUnsafeBinaryFormatterSerialization { get; init; } = true;

    /// <summary>
    /// 校验监听参数。
    /// </summary>
    public void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ListenIp);

        if (!IPAddress.TryParse(ListenIp, out var address)
            || address.AddressFamily != AddressFamily.InterNetwork)
        {
            throw new ArgumentException(
                "Socket 监听地址必须是有效 IPv4 地址。",
                nameof(ListenIp));
        }

        if (Port is < 1 or > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(Port),
                "Socket 监听端口必须位于 1 到 65535 之间。");
        }

        if (MaxClientNum <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaxClientNum),
                "最大客户端数必须大于 0。");
        }

        if (ClientStatePollInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ClientStatePollInterval),
                "客户端状态轮询周期必须大于 0。");
        }
    }
}

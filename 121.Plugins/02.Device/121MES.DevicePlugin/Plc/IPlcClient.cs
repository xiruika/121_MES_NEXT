namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 定义 PLC 连接客户端的最小生命周期能力。
/// </summary>
public interface IPlcClient : IAsyncDisposable
{
    /// <summary>
    /// 当底层 PLC 客户端上报消息时发生。
    /// </summary>
    event EventHandler<PlcClientMessageEventArgs>? MessageReceived;

    /// <summary>
    /// 异步建立连接。底层同步驱动会在专用后台任务中执行。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>连接是否建立成功。</returns>
    Task<bool> ConnectAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 异步执行底层重连。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>重连是否成功。</returns>
    Task<bool> ReconnectAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 读取底层客户端当前的 Connected 状态。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>底层客户端当前是否连接。</returns>
    Task<bool> GetConnectedStateAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 关闭连接并释放底层连接对象。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    Task DisconnectAsync(CancellationToken cancellationToken);
}

/// <summary>
/// 创建指定端口 PLC 客户端实例。
/// </summary>
public interface IPlcClientFactory
{
    /// <summary>
    /// 创建 PLC 客户端。
    /// </summary>
    /// <param name="portName">旧项目中用于标识客户端 Section 的端口名称。</param>
    /// <param name="settings">PLC 连接参数。</param>
    /// <returns>新的 PLC 客户端实例。</returns>
    IPlcClient Create(
        string portName,
        PlcConnectionSettings settings);
}

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// PLC 连接生命周期状态。
/// </summary>
public enum PlcConnectionState
{
    /// <summary>当前未连接。</summary>
    Disconnected,

    /// <summary>正在建立连接。</summary>
    Connecting,

    /// <summary>当前连接可用。</summary>
    Connected,

    /// <summary>正在执行重连。</summary>
    Reconnecting,

    /// <summary>最近一次连接操作失败。</summary>
    Faulted,

    /// <summary>连接服务已释放。</summary>
    Disposed
}

/// <summary>
/// 描述一次 PLC 连接状态变化。
/// </summary>
/// <param name="portName">PLC 端口名称。</param>
/// <param name="oldState">变化前状态。</param>
/// <param name="newState">变化后状态。</param>
/// <param name="reconnectAttempt">当前连续重连次数。</param>
/// <param name="timestamp">状态发生变化的时间。</param>
/// <param name="exception">关联异常；没有异常时为 null。</param>
public sealed class PlcConnectionStateChangedEventArgs(
    string portName,
    PlcConnectionState oldState,
    PlcConnectionState newState,
    int reconnectAttempt,
    DateTimeOffset timestamp,
    Exception? exception) : EventArgs
{
    /// <summary>获取 PLC 端口名称。</summary>
    public string PortName { get; } =
        portName ?? throw new ArgumentNullException(nameof(portName));

    /// <summary>获取变化前状态。</summary>
    public PlcConnectionState OldState { get; } = oldState;

    /// <summary>获取变化后状态。</summary>
    public PlcConnectionState NewState { get; } = newState;

    /// <summary>获取当前连续重连次数。</summary>
    public int ReconnectAttempt { get; } = reconnectAttempt;

    /// <summary>获取状态变化时间。</summary>
    public DateTimeOffset Timestamp { get; } = timestamp;

    /// <summary>获取本次状态变化关联的异常。</summary>
    public Exception? Exception { get; } = exception;
}

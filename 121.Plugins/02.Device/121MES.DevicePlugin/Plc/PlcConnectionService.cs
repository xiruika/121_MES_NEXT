using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 管理单个 PLC 端口的连接、断线检测、重连和状态通知。
/// </summary>
public sealed class PlcConnectionService : IAsyncDisposable
{
    private readonly IPlcClientFactory _clientFactory;
    private readonly ILogService _logService;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _operationGate = new(1, 1);

    private IPlcClient? _client;
    private int _connectionRequested;
    private int _disposeRequested;
    private int _state = (int)PlcConnectionState.Disconnected;
    private int _reconnectAttempt;
    private DateTimeOffset? _nextReconnectAt;

    /// <summary>
    /// 初始化 PLC 连接服务。
    /// </summary>
    /// <param name="portName">PLC 端口名称。</param>
    /// <param name="settings">PLC 连接参数。</param>
    /// <param name="clientFactory">PLC 客户端工厂。</param>
    /// <param name="logService">统一日志服务。</param>
    /// <param name="timeProvider">时间提供器，测试时可替换。</param>
    public PlcConnectionService(
        string portName,
        PlcConnectionSettings settings,
        IPlcClientFactory clientFactory,
        ILogService logService,
        TimeProvider? timeProvider = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(portName);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(clientFactory);
        ArgumentNullException.ThrowIfNull(logService);

        settings.Validate();

        PortName = portName;
        Settings = settings;
        _clientFactory = clientFactory;
        _logService = logService;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// 当连接状态发生实际变化时发生。
    /// </summary>
    public event EventHandler<PlcConnectionStateChangedEventArgs>?
        ConnectionStateChanged;

    /// <summary>
    /// 当底层客户端上报消息时发生。
    /// </summary>
    public event EventHandler<PlcClientMessageEventArgs>? ClientMessageReceived;

    /// <summary>
    /// 获取端口名称。
    /// </summary>
    public string PortName { get; }

    /// <summary>
    /// 获取当前连接参数。
    /// </summary>
    public PlcConnectionSettings Settings { get; }

    /// <summary>
    /// 获取当前连接状态。
    /// </summary>
    public PlcConnectionState State =>
        (PlcConnectionState)Volatile.Read(ref _state);

    /// <summary>
    /// 获取当前连续重连次数。
    /// </summary>
    public int ReconnectAttempt => Volatile.Read(ref _reconnectAttempt);

    /// <summary>
    /// 异步建立连接。连接异常会记录日志并返回 false。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>连接是否成功。</returns>
    public async Task<bool> ConnectAsync(
        CancellationToken cancellationToken)
    {
        var transitions =
            new List<PlcConnectionStateChangedEventArgs>();
        var connected = false;

        await _operationGate.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            ThrowIfDisposed();
            Volatile.Write(ref _connectionRequested, 1);
            connected = await ConnectCoreAsync(
                    cancellationToken,
                    transitions)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            await ReleaseClientAsync().ConfigureAwait(false);
            AddTransition(
                transitions,
                PlcConnectionState.Disconnected,
                exception: null);
            SafeLogInfo("端口连接已取消。");
            throw;
        }
        catch (Exception exception)
        {
            AddTransition(
                transitions,
                PlcConnectionState.Faulted,
                exception);
            SafeLogError("端口连接异常。", exception);
            await ReleaseClientAsync().ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
            PublishTransitions(transitions);
        }

        return connected;
    }

    /// <summary>
    /// 异步关闭连接并释放底层客户端资源。
    /// </summary>
    /// <param name="cancellationToken">用于等待服务空闲的取消令牌。</param>
    public async Task DisconnectAsync(
        CancellationToken cancellationToken)
    {
        var transitions =
            new List<PlcConnectionStateChangedEventArgs>();

        await _operationGate.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            if (State == PlcConnectionState.Disposed)
            {
                return;
            }

            Volatile.Write(ref _connectionRequested, 0);
            await ReleaseClientAsync().ConfigureAwait(false);
            AddTransition(
                transitions,
                PlcConnectionState.Disconnected,
                exception: null);
        }
        finally
        {
            _operationGate.Release();
            PublishTransitions(transitions);
        }
    }

    /// <summary>
    /// 主动执行一次重连。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>重连是否成功。</returns>
    public async Task<bool> ReconnectAsync(
        CancellationToken cancellationToken)
    {
        var transitions =
            new List<PlcConnectionStateChangedEventArgs>();
        var connected = false;

        await _operationGate.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            ThrowIfDisposed();

            if (Volatile.Read(ref _connectionRequested) == 0
                || _client is null)
            {
                AddTransition(
                    transitions,
                    PlcConnectionState.Disconnected,
                    exception: null);
                return false;
            }

            AddTransition(
                transitions,
                PlcConnectionState.Reconnecting,
                exception: null);

            connected = await _client.ReconnectAsync(cancellationToken)
                .ConfigureAwait(false);

            if (connected)
            {
                MarkReconnectSucceeded(transitions);
            }
            else
            {
                MarkReconnectFailed(transitions, exception: null);
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            await ReleaseClientAsync().ConfigureAwait(false);
            ScheduleNextReconnect();
            AddTransition(
                transitions,
                PlcConnectionState.Disconnected,
                exception: null);
            SafeLogInfo("端口重连已取消。");
            throw;
        }
        catch (Exception exception)
        {
            ScheduleNextReconnect();
            AddTransition(
                transitions,
                PlcConnectionState.Faulted,
                exception);
            SafeLogError("端口主动重连异常。", exception);
        }
        finally
        {
            _operationGate.Release();
            PublishTransitions(transitions);
        }

        return connected;
    }

    /// <summary>
    /// 检查旧 Connected 状态，并在需要时按 200ms 间隔自动重连。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>当前是否已连接。</returns>
    public async Task<bool> EnsureConnectedAsync(
        CancellationToken cancellationToken)
    {
        var transitions =
            new List<PlcConnectionStateChangedEventArgs>();
        var connected = false;

        await _operationGate.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            ThrowIfDisposed();

            if (Volatile.Read(ref _connectionRequested) == 0)
            {
                return false;
            }

            if (_client is null)
            {
                connected = await ConnectCoreAsync(
                        cancellationToken,
                        transitions)
                    .ConfigureAwait(false);
                return connected;
            }

            if (State == PlcConnectionState.Connected)
            {
                connected = await _client
                    .GetConnectedStateAsync(cancellationToken)
                    .ConfigureAwait(false);

                if (connected)
                {
                    return true;
                }

                ScheduleNextReconnect();
                AddTransition(
                    transitions,
                    PlcConnectionState.Disconnected,
                    exception: null);
                SafeLogAlarm($"{PortName}断开连接！");

                // 与旧轮询一致：本周期只上报断开，下一周期才尝试重连。
                return false;
            }

            if (!CanAttemptReconnect())
            {
                return false;
            }

            var attempt = Interlocked.Increment(ref _reconnectAttempt);
            AddTransition(
                transitions,
                PlcConnectionState.Reconnecting,
                exception: null);

            try
            {
                connected = await _client
                    .ReconnectAsync(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                await ReleaseClientAsync().ConfigureAwait(false);
                ScheduleNextReconnect();
                AddTransition(
                    transitions,
                    PlcConnectionState.Disconnected,
                    exception: null);
                SafeLogInfo("端口自动重连已取消。");
                throw;
            }
            catch (Exception exception)
            {
                ScheduleNextReconnect();
                AddTransition(
                    transitions,
                    PlcConnectionState.Faulted,
                    exception);

                if (attempt == 1
                    || ShouldLogReconnectFailure(attempt))
                {
                    SafeLogError(
                        $"{PortName}重连失败({attempt}次)！",
                        exception);
                }

                return false;
            }

            if (connected)
            {
                MarkReconnectSucceeded(transitions);
            }
            else
            {
                MarkReconnectFailed(transitions, exception: null);
                if (ShouldLogReconnectFailure(attempt))
                {
                    SafeLogAlarm(
                        $"{PortName}重连失败({attempt}次)！");
                }
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            await ReleaseClientAsync().ConfigureAwait(false);
            AddTransition(
                transitions,
                PlcConnectionState.Disconnected,
                exception: null);
            throw;
        }
        catch (Exception exception)
        {
            ScheduleNextReconnect();
            AddTransition(
                transitions,
                PlcConnectionState.Faulted,
                exception);
            SafeLogError("端口连接状态检查异常。", exception);
        }
        finally
        {
            _operationGate.Release();
            PublishTransitions(transitions);
        }

        return connected;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeRequested, 1) != 0)
        {
            return;
        }

        var transitions =
            new List<PlcConnectionStateChangedEventArgs>();

        await _operationGate.WaitAsync().ConfigureAwait(false);

        try
        {
            Volatile.Write(ref _connectionRequested, 0);
            await ReleaseClientAsync().ConfigureAwait(false);
            AddTransition(
                transitions,
                PlcConnectionState.Disposed,
                exception: null);
        }
        finally
        {
            _operationGate.Release();
        }

        PublishTransitions(transitions);
        _operationGate.Dispose();
    }

    private async Task<bool> ConnectCoreAsync(
        CancellationToken cancellationToken,
        ICollection<PlcConnectionStateChangedEventArgs> transitions)
    {
        if (_client is null)
        {
            _client = CreateClient();
        }
        else
        {
            var currentlyConnected = await _client
                .GetConnectedStateAsync(cancellationToken)
                .ConfigureAwait(false);

            if (currentlyConnected)
            {
                Interlocked.Exchange(ref _reconnectAttempt, 0);
                _nextReconnectAt = null;
                AddTransition(
                    transitions,
                    PlcConnectionState.Connected,
                    exception: null);
                return true;
            }
        }

        AddTransition(
            transitions,
            PlcConnectionState.Connecting,
            exception: null);

        var connected = await _client.ConnectAsync(cancellationToken)
            .ConfigureAwait(false);

        if (connected)
        {
            Interlocked.Exchange(ref _reconnectAttempt, 0);
            _nextReconnectAt = null;
            AddTransition(
                transitions,
                PlcConnectionState.Connected,
                exception: null);
            SafeLogInfo("端口连接成功。");
        }
        else
        {
            AddTransition(
                transitions,
                PlcConnectionState.Disconnected,
                exception: null);
            SafeLogAlarm("端口连接失败！");
        }

        return connected;
    }

    private IPlcClient CreateClient()
    {
        var client = _clientFactory.Create(PortName, Settings);
        client.MessageReceived += OnClientMessageReceived;
        return client;
    }

    private async Task ReleaseClientAsync()
    {
        var client = Interlocked.Exchange(ref _client, null);
        if (client is null)
        {
            return;
        }

        client.MessageReceived -= OnClientMessageReceived;

        try
        {
            await client.DisconnectAsync(CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            SafeLogError("关闭 PLC 客户端异常。", exception);
        }

        try
        {
            await client.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            SafeLogError("释放 PLC 客户端异常。", exception);
        }
    }

    private void MarkReconnectSucceeded(
        ICollection<PlcConnectionStateChangedEventArgs> transitions)
    {
        Interlocked.Exchange(ref _reconnectAttempt, 0);
        _nextReconnectAt = null;
        AddTransition(
            transitions,
            PlcConnectionState.Connected,
            exception: null);
        SafeLogInfo($"{PortName}重连成功！");
    }

    private void MarkReconnectFailed(
        ICollection<PlcConnectionStateChangedEventArgs> transitions,
        Exception? exception)
    {
        ScheduleNextReconnect();
        AddTransition(
            transitions,
            PlcConnectionState.Disconnected,
            exception);
    }

    private bool CanAttemptReconnect()
    {
        if (_nextReconnectAt is null)
        {
            return true;
        }

        return _timeProvider.GetUtcNow() >= _nextReconnectAt.Value;
    }

    private void ScheduleNextReconnect()
    {
        _nextReconnectAt =
            _timeProvider.GetUtcNow() + PlcLegacyTiming.ReconnectInterval;
    }

    private static bool ShouldLogReconnectFailure(int attempt)
        => attempt > 0
            && attempt % PlcLegacyTiming.ReconnectLogFrequency == 0;

    private void AddTransition(
        ICollection<PlcConnectionStateChangedEventArgs> transitions,
        PlcConnectionState newState,
        Exception? exception)
    {
        var oldState = (PlcConnectionState)Volatile.Read(ref _state);
        if (oldState == newState)
        {
            return;
        }

        Volatile.Write(ref _state, (int)newState);
        transitions.Add(
            new PlcConnectionStateChangedEventArgs(
                PortName,
                oldState,
                newState,
                ReconnectAttempt,
                _timeProvider.GetUtcNow(),
                exception));
    }

    private void PublishTransitions(
        IEnumerable<PlcConnectionStateChangedEventArgs> transitions)
    {
        foreach (var transition in transitions)
        {
            var handlers = ConnectionStateChanged?.GetInvocationList();
            if (handlers is null)
            {
                continue;
            }

            foreach (var handler in handlers)
            {
                try
                {
                    ((EventHandler<PlcConnectionStateChangedEventArgs>)handler)
                        .Invoke(this, transition);
                }
                catch (Exception exception)
                {
                    SafeLogError(
                        "PLC 连接状态通知处理异常。",
                        exception);
                }
            }
        }
    }

    private void OnClientMessageReceived(
        object? sender,
        PlcClientMessageEventArgs eventArgs)
    {
        var handlers = ClientMessageReceived?.GetInvocationList();
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers)
        {
            try
            {
                ((EventHandler<PlcClientMessageEventArgs>)handler)
                    .Invoke(this, eventArgs);
            }
            catch (Exception exception)
            {
                SafeLogError(
                    "PLC 客户端消息通知处理异常。",
                    exception);
            }
        }
    }

    private void SafeLogInfo(string message)
    {
        try
        {
            _logService.Info(message, PortName);
        }
        catch
        {
        }
    }

    private void SafeLogAlarm(string message)
    {
        try
        {
            _logService.Alarm(message, PortName);
        }
        catch
        {
        }
    }

    private void SafeLogError(
        string message,
        Exception exception)
    {
        try
        {
            _logService.Error(message, exception, PortName);
        }
        catch
        {
        }
    }

    private void SafeLogError(string message)
    {
        try
        {
            _logService.Error(message, PortName);
        }
        catch
        {
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            Volatile.Read(ref _disposeRequested) != 0,
            this);
    }
}

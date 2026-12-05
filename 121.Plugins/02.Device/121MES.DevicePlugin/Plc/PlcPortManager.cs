using System.Diagnostics;
using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 管理多个 PLC 端口，并为 Signal/MES 端口提供统一轮询机制。
/// </summary>
public sealed class PlcPortManager : IAsyncDisposable
{
    private readonly IPlcClientFactory _clientFactory;
    private readonly ILogService _logService;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly object _portsSyncRoot = new();
    private readonly Dictionary<string, PlcPort> _ports =
        new(StringComparer.Ordinal);

    private CancellationTokenSource? _runCancellation;
    private Task[] _runTasks = [];
    private int _disposeRequested;

    /// <summary>
    /// 初始化 PLC 端口管理服务。
    /// </summary>
    /// <param name="clientFactory">PLC 客户端工厂。</param>
    /// <param name="logService">统一日志服务。</param>
    /// <param name="timeProvider">时间提供器。</param>
    public PlcPortManager(
        IPlcClientFactory clientFactory,
        ILogService logService,
        TimeProvider? timeProvider = null)
    {
        _clientFactory = clientFactory
            ?? throw new ArgumentNullException(nameof(clientFactory));
        _logService = logService
            ?? throw new ArgumentNullException(nameof(logService));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// 当一个受管端口连接状态变化时发生。
    /// </summary>
    public event EventHandler<PlcConnectionStateChangedEventArgs>?
        PortConnectionStateChanged;

    /// <summary>
    /// 当一个受管端口收到 PLC 客户端消息时发生。
    /// </summary>
    public event EventHandler<PlcClientMessageEventArgs>?
        PortClientMessageReceived;

    /// <summary>
    /// 注册一个 PLC 端口。端口只能在管理服务启动前注册。
    /// </summary>
    /// <param name="options">端口配置。</param>
    /// <param name="communicationUnits">按执行顺序排列的通讯单元。</param>
    /// <returns>注册后的端口。</returns>
    public PlcPort RegisterPort(
        PlcPortOptions options,
        IEnumerable<IPlcCommunicationUnit>? communicationUnits = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        ThrowIfDisposed();

        lock (_portsSyncRoot)
        {
            if (_runCancellation is not null)
            {
                throw new InvalidOperationException(
                    "PLC 端口管理服务运行期间不能注册新端口。");
            }

            if (_ports.ContainsKey(options.Name))
            {
                throw new ArgumentException(
                    $"PLC 端口 '{options.Name}' 已被注册。",
                    nameof(options));
            }

            var connectionService = new PlcConnectionService(
                options.Name,
                options.Connection,
                _clientFactory,
                _logService,
                _timeProvider);
            var port = new PlcPort(options, connectionService);

            if (communicationUnits is not null)
            {
                port.ReplaceCommunicationUnits(communicationUnits);
            }

            port.ConnectionStateChanged += OnPortConnectionStateChanged;
            port.ClientMessageReceived += OnPortClientMessageReceived;
            _ports.Add(options.Name, port);

            return port;
        }
    }

    /// <summary>
    /// 启动所有已注册端口的连接和轮询。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        await _lifecycleGate.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            PlcPort[] ports;
            CancellationTokenSource runCancellation;

            lock (_portsSyncRoot)
            {
                if (_runCancellation is not null)
                {
                    return;
                }

                ports = _ports.Values.ToArray();
                runCancellation = new CancellationTokenSource();
                _runCancellation = runCancellation;
                _runTasks = [];
            }

            Task[] runTasks = [];

            try
            {
                var connectionResults = await Task.WhenAll(
                        ports.Select(
                            port => port.ConnectAsync(
                                cancellationToken)))
                    .ConfigureAwait(false);

                cancellationToken.ThrowIfCancellationRequested();

                var failedPortNames = ports
                    .Where(
                        (_, index) => !connectionResults[index])
                    .Select(port => port.Name)
                    .ToArray();

                if (failedPortNames.Length > 0)
                {
                    throw new InvalidOperationException(
                        "PLC 端口连接失败："
                        + string.Join(", ", failedPortNames));
                }

                var token = runCancellation.Token;
                runTasks = ports
                    .Select(port => RunPortAsync(port, token))
                    .ToArray();

                lock (_portsSyncRoot)
                {
                    if (!ReferenceEquals(
                            _runCancellation,
                            runCancellation))
                    {
                        throw new InvalidOperationException(
                            "PLC 端口管理器运行状态已被意外修改。");
                    }

                    _runTasks = runTasks;
                }

                SafeLogInfo(
                    $"PLC 连接底座已启动，端口数：{ports.Length}。");
            }
            catch
            {
                await RollbackStartAsync(
                        runCancellation,
                        runTasks,
                        ports)
                    .ConfigureAwait(false);
                throw;
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <summary>
    /// 停止所有端口轮询并关闭连接。
    /// </summary>
    /// <param name="cancellationToken">用于等待管理服务空闲的取消令牌。</param>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _lifecycleGate.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        CancellationTokenSource? runCancellation;
        Task[] runTasks;
        PlcPort[] ports;

        try
        {
            lock (_portsSyncRoot)
            {
                runCancellation = _runCancellation;
                runTasks = _runTasks;
                ports = _ports.Values.ToArray();
            }

            if (runCancellation is null)
            {
                return;
            }

            try
            {
                await runCancellation.CancelAsync().ConfigureAwait(false);
                await Task.WhenAll(runTasks).ConfigureAwait(false);
            }
            finally
            {
                await DisconnectPortsAsync(ports).ConfigureAwait(false);

                lock (_portsSyncRoot)
                {
                    if (ReferenceEquals(
                            _runCancellation,
                            runCancellation))
                    {
                        _runCancellation = null;
                        _runTasks = [];
                    }
                }

                runCancellation.Dispose();
            }

            SafeLogInfo("PLC 连接底座已停止。");
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <summary>
    /// 异步连接指定端口。
    /// </summary>
    public Task<bool> ConnectAsync(
        string portName,
        CancellationToken cancellationToken)
        => GetPort(portName).ConnectAsync(cancellationToken);

    /// <summary>
    /// 异步断开指定端口。
    /// </summary>
    public Task DisconnectAsync(
        string portName,
        CancellationToken cancellationToken)
        => GetPort(portName).DisconnectAsync(cancellationToken);

    /// <summary>
    /// 异步重连指定端口。
    /// </summary>
    public Task<bool> ReconnectAsync(
        string portName,
        CancellationToken cancellationToken)
        => GetPort(portName).ReconnectAsync(cancellationToken);

    /// <summary>
    /// 执行指定端口的一次轮询周期。
    /// </summary>
    public Task PollOnceAsync(
        string portName,
        CancellationToken cancellationToken)
        => GetPort(portName).ProcessCycleAsync(cancellationToken);

    /// <summary>
    /// 获取指定端口。
    /// </summary>
    /// <param name="portName">端口名称。</param>
    /// <returns>匹配的端口。</returns>
    public PlcPort GetPort(string portName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(portName);
        ThrowIfDisposed();

        lock (_portsSyncRoot)
        {
            if (_ports.TryGetValue(portName, out var port))
            {
                return port;
            }
        }

        throw new KeyNotFoundException(
            $"未找到 PLC 端口 '{portName}'。");
    }

    /// <summary>
    /// 获取所有端口状态快照。
    /// </summary>
    public IReadOnlyDictionary<string, PlcConnectionState> GetStates()
    {
        lock (_portsSyncRoot)
        {
            return _ports.ToDictionary(
                pair => pair.Key,
                pair => pair.Value.State,
                StringComparer.Ordinal);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeRequested, 1) != 0)
        {
            return;
        }

        await StopAsync(CancellationToken.None).ConfigureAwait(false);

        PlcPort[] ports;
        lock (_portsSyncRoot)
        {
            ports = _ports.Values.ToArray();
            _ports.Clear();
        }

        foreach (var port in ports)
        {
            port.ConnectionStateChanged -= OnPortConnectionStateChanged;
            port.ClientMessageReceived -= OnPortClientMessageReceived;
            await port.DisposeAsync().ConfigureAwait(false);
        }

        _lifecycleGate.Dispose();
    }

    private async Task RollbackStartAsync(
        CancellationTokenSource runCancellation,
        Task[] runTasks,
        IReadOnlyList<PlcPort> ports)
    {
        try
        {
            await runCancellation.CancelAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            SafeLogError("取消 PLC 启动过程异常。", exception);
        }

        if (runTasks.Length > 0)
        {
            try
            {
                await Task.WhenAll(runTasks).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                SafeLogError("等待 PLC 启动回滚任务异常。", exception);
            }
        }

        await DisconnectPortsAsync(ports).ConfigureAwait(false);

        lock (_portsSyncRoot)
        {
            if (ReferenceEquals(
                    _runCancellation,
                    runCancellation))
            {
                _runCancellation = null;
                _runTasks = [];
            }
        }

        runCancellation.Dispose();
    }

    private async Task RunPortAsync(
        PlcPort port,
        CancellationToken cancellationToken)
    {
        await Task.Yield();

        while (!cancellationToken.IsCancellationRequested)
        {
            var startedTimestamp = Stopwatch.GetTimestamp();

            try
            {
                await port.ProcessCycleAsync(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                SafeLogError(
                    $"PLC 端口 '{port.Name}' 轮询异常。",
                    exception);
            }

            var elapsed = Stopwatch.GetElapsedTime(startedTimestamp);
            var remainingDelay = port.PollInterval - elapsed;

            if (remainingDelay <= TimeSpan.Zero)
            {
                continue;
            }

            try
            {
                await Task.Delay(remainingDelay, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task DisconnectPortsAsync(IEnumerable<PlcPort> ports)
    {
        foreach (var port in ports)
        {
            try
            {
                await port.DisconnectAsync(CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                SafeLogError(
                    $"PLC 端口 '{port.Name}' 断开异常。",
                    exception);
            }
        }
    }

    private void OnPortConnectionStateChanged(
        object? sender,
        PlcConnectionStateChangedEventArgs eventArgs)
    {
        InvokeSafely(
            PortConnectionStateChanged,
            eventArgs,
            "PLC 端口连接状态通知异常。");
    }

    private void OnPortClientMessageReceived(
        object? sender,
        PlcClientMessageEventArgs eventArgs)
    {
        InvokeSafely(
            PortClientMessageReceived,
            eventArgs,
            "PLC 端口客户端消息通知异常。");
    }

    private void InvokeSafely<TEventArgs>(
        EventHandler<TEventArgs>? eventHandler,
        TEventArgs eventArgs,
        string errorMessage)
        where TEventArgs : EventArgs
    {
        var handlers = eventHandler?.GetInvocationList();
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers)
        {
            try
            {
                ((EventHandler<TEventArgs>)handler)
                    .Invoke(this, eventArgs);
            }
            catch (Exception exception)
            {
                SafeLogError(errorMessage, exception);
            }
        }
    }

    private void SafeLogInfo(string message)
    {
        try
        {
            _logService.Info(message, nameof(PlcPortManager));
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
            _logService.Error(
                message,
                exception,
                nameof(PlcPortManager));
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

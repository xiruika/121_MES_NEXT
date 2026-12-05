using System.Reflection;
using System.Net.Sockets;
using Mes121.Contracts.Logging;
using MYSocket;

namespace Mes121.DevicePlugin.Socket;

/// <summary>
/// 封装旧 MYSocket.SocketServer 的启动、停止、接收、发送和客户端状态通知。
/// </summary>
public sealed class LegacySocketServerService : IAsyncDisposable
{
    private const int MessageLevelInfo = 1;
    private const int MessageLevelAlarm = 2;
    private const int StartAttemptCount = 10;

    private static readonly TimeSpan StartRetryDelay =
        TimeSpan.FromMilliseconds(50);

    private static readonly FieldInfo? ClientArrayField =
        typeof(SocketServer).GetField(
            "ClientArr",
            BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? ServerSocketField =
        typeof(SocketServer).GetField(
            "Server",
            BindingFlags.Instance | BindingFlags.NonPublic);

    private readonly ILogService _logService;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);

    private SocketServer? _server;
    private SocketServerOptions? _options;
    private CancellationTokenSource? _monitorCancellation;
    private Task? _monitorTask;
    private bool[] _clientStates = [];
    private string?[] _clientAddresses = [];
    private int _isRunning;
    private int _disposeRequested;
    private bool _binaryFormatterLeaseHeld;

    /// <summary>
    /// 初始化旧 Socket 服务端封装。
    /// </summary>
    /// <param name="logService">统一日志服务。</param>
    public LegacySocketServerService(ILogService logService)
    {
        _logService = logService
            ?? throw new ArgumentNullException(nameof(logService));
    }

    /// <summary>
    /// 当客户端连接或断开时发生。
    /// </summary>
    public event EventHandler<SocketClientConnectionChangedEventArgs>?
        ClientConnectionChanged;

    /// <summary>
    /// 当旧服务端收到设备数据包时发生。
    /// </summary>
    public event EventHandler<SocketDataReceivedEventArgs>? DataReceived;

    /// <summary>
    /// 当旧服务端上报信息、报警或错误时发生。
    /// </summary>
    public event EventHandler<SocketServerMessageEventArgs>?
        MessageReceived;

    /// <summary>
    /// 获取服务端当前是否运行。
    /// </summary>
    public bool IsRunning => Volatile.Read(ref _isRunning) != 0;

    /// <summary>
    /// 异步启动旧 Socket 服务端。
    /// </summary>
    /// <param name="options">监听参数。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>服务端已运行或本次启动成功时为 true。</returns>
    public async Task<bool> StartAsync(
        SocketServerOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);

        await _lifecycleGate.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        SocketServer? server = null;

        try
        {
            ThrowIfDisposed();
            options.Validate();

            if (IsRunning)
            {
                return true;
            }

            if (!ValidateLegacyReflectionDependencies())
            {
                return false;
            }

            if (!EnableLegacyBinaryFormatter(options))
            {
                return false;
            }

            server = await StartServerWithRetryAsync(
                    options,
                    cancellationToken)
                .ConfigureAwait(false);
            ValidateLegacyServerInstanceReflection(server);
            cancellationToken.ThrowIfCancellationRequested();

            _server = server;
            _options = options;
            _clientStates = new bool[options.MaxClientNum];
            _clientAddresses = new string?[options.MaxClientNum];

            Volatile.Write(ref _isRunning, 1);
            _monitorCancellation = new CancellationTokenSource();
            _monitorTask = MonitorClientsAsync(
                server,
                options.ClientStatePollInterval,
                _monitorCancellation.Token);

            SafeLogInfo(
                $"Socket 服务端已启动：{options.ListenIp}:{options.Port}，"
                + $"最大客户端数 {options.MaxClientNum}。");
            return true;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            if (server is not null)
            {
                await CleanupServerAsync(server).ConfigureAwait(false);
            }

            ReleaseLegacyBinaryFormatter();
            throw;
        }
        catch (Exception exception)
        {
            if (server is not null)
            {
                await CleanupServerAsync(server).ConfigureAwait(false);
            }

            ReleaseLegacyBinaryFormatter();
            SafeLogError("Socket 服务端启动失败。", exception);
            return false;
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <summary>
    /// 异步停止旧 Socket 服务端。
    /// </summary>
    /// <param name="cancellationToken">用于等待服务空闲的取消令牌。</param>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _lifecycleGate.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        CancellationTokenSource? monitorCancellation = null;

        try
        {
            var server = _server;
            monitorCancellation = _monitorCancellation;
            var monitorTask = _monitorTask;

            if (server is null
                && monitorCancellation is null
                && monitorTask is null)
            {
                Volatile.Write(ref _isRunning, 0);
                return;
            }

            Volatile.Write(ref _isRunning, 0);
            _server = null;
            _monitorCancellation = null;
            _monitorTask = null;

            if (monitorCancellation is not null)
            {
                try
                {
                    await monitorCancellation.CancelAsync()
                        .ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    SafeLogError(
                        "取消 Socket 客户端状态监控异常。",
                        exception);
                }
            }

            if (monitorTask is not null)
            {
                try
                {
                    await monitorTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                    when (monitorCancellation?.IsCancellationRequested == true)
                {
                }
                catch (Exception exception)
                {
                    SafeLogError(
                        "Socket 客户端状态监控停止异常。",
                        exception);
                }
            }

            var disconnectedEvents = CreateDisconnectedEvents();

            if (server is not null)
            {
                try
                {
                    await Task.Run(server.Close, CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    SafeLogError("Socket 服务端关闭异常。", exception);
                }
                finally
                {
                    ForceCloseLegacyResources(server);
                    DetachServerEvents(server);
                }
            }

            PublishDisconnectedEvents(disconnectedEvents);

            SafeLogInfo("Socket 服务端已停止。");
        }
        finally
        {
            monitorCancellation?.Dispose();
            _options = null;
            _clientStates = [];
            _clientAddresses = [];
            ReleaseLegacyBinaryFormatter();
            _lifecycleGate.Release();
        }
    }

    /// <summary>
    /// 按旧广播语义向全部在线客户端发送一个数据包。
    /// </summary>
    /// <param name="data">旧 Socket 数据包。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>发送调用是否完成。</returns>
    public async Task<bool> SendAsync(
        SocketTransferDataKit data,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);

        await _lifecycleGate.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            ThrowIfDisposed();

            var server = _server;
            if (!IsRunning || server is null)
            {
                SafeLogError("Socket 服务端尚未启动，无法发送数据。");
                return false;
            }

            await Task.Run(
                    () => server.Send(data),
                    cancellationToken)
                .ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            SafeLogError("Socket 服务端发送数据异常。", exception);
            return false;
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeRequested, 1) != 0)
        {
            return;
        }

        try
        {
            await StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            ClientConnectionChanged = null;
            DataReceived = null;
            MessageReceived = null;
            _lifecycleGate.Dispose();
        }
    }

    private bool EnableLegacyBinaryFormatter(SocketServerOptions options)
    {
        if (!options.EnableUnsafeBinaryFormatterSerialization)
        {
            SafeLogError(
                "旧 MYSocket 协议使用 BinaryFormatter。"
                + "当前配置禁止启用兼容开关，服务端拒绝启动。");
            return false;
        }

        var enabledByLease =
            LegacyBinaryFormatterCompatibility.Acquire();
        _binaryFormatterLeaseHeld = true;

        if (enabledByLease)
        {
            SafeLogAlarm(
                "已显式启用旧 Socket BinaryFormatter 线格式。"
                + "该协议不包含长度帧，且反序列化不受信任网络数据存在安全风险；"
                + "仅允许可信设备客户端接入。");
        }

        return true;
    }

    private bool ValidateLegacyReflectionDependencies()
    {
        if (ClientArrayField is null)
        {
            SafeLogError(
                "旧 MYSocket.SocketServer.ClientArr 私有字段不存在，"
                + "拒绝启动 Socket 服务端。");
            return false;
        }

        if (!ClientArrayField.FieldType.IsArray)
        {
            SafeLogError(
                "旧 MYSocket.SocketServer.ClientArr 字段类型不是数组，"
                + $"实际类型为 {ClientArrayField.FieldType.FullName}，"
                + "拒绝启动 Socket 服务端。");
            return false;
        }

        var clientElementType =
            ClientArrayField.FieldType.GetElementType();
        if (clientElementType is null
            || !typeof(SocketClient).IsAssignableFrom(clientElementType))
        {
            SafeLogError(
                "旧 MYSocket.SocketServer.ClientArr 数组元素类型无效，"
                + $"实际类型为 {clientElementType?.FullName ?? "未知"}，"
                + "拒绝启动 Socket 服务端。");
            return false;
        }

        if (ServerSocketField is null)
        {
            SafeLogError(
                "旧 MYSocket.SocketServer.Server 私有字段不存在，"
                + "拒绝启动 Socket 服务端。");
            return false;
        }

        if (!typeof(global::System.Net.Sockets.Socket)
                .IsAssignableFrom(ServerSocketField.FieldType))
        {
            SafeLogError(
                "旧 MYSocket.SocketServer.Server 字段类型不是 Socket，"
                + $"实际类型为 {ServerSocketField.FieldType.FullName}，"
                + "拒绝启动 Socket 服务端。");
            return false;
        }

        return true;
    }

    private void ValidateLegacyServerInstanceReflection(
        SocketServer server)
    {
        if (ClientArrayField?.GetValue(server) is not Array)
        {
            throw new InvalidOperationException(
                "旧 MYSocket.SocketServer.ClientArr 运行实例不可用，"
                + "Socket 服务端启动已回滚。");
        }

        if (ServerSocketField?.GetValue(server)
            is not global::System.Net.Sockets.Socket)
        {
            throw new InvalidOperationException(
                "旧 MYSocket.SocketServer.Server 运行实例不可用，"
                + "Socket 服务端启动已回滚。");
        }
    }

    private void ReleaseLegacyBinaryFormatter()
    {
        if (!_binaryFormatterLeaseHeld)
        {
            return;
        }

        _binaryFormatterLeaseHeld = false;

        try
        {
            if (LegacyBinaryFormatterCompatibility.Release())
            {
                SafeLogInfo(
                    "旧 Socket 服务已停止，已关闭由 DevicePlugin "
                    + "启用的 BinaryFormatter 兼容开关。");
            }
        }
        catch (Exception exception)
        {
            SafeLogError(
                "恢复 Socket BinaryFormatter 兼容开关异常。",
                exception);
        }
    }

    private async Task MonitorClientsAsync(
        SocketServer server,
        TimeSpan pollInterval,
        CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                PollClientStates(server);
                await Task.Delay(pollInterval, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            SafeLogError(
                "Socket 客户端连接状态监控异常，已停止监控。",
                exception);
        }
    }

    private async Task<SocketServer> StartServerWithRetryAsync(
        SocketServerOptions options,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= StartAttemptCount; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var server = new SocketServer(
                options.ListenIp,
                options.Port,
                options.MaxClientNum);
            server.eventReceiveData += OnLegacyDataReceived;
            server.SocketMsgCallBackEvent += OnLegacyMessage;

            try
            {
                await Task.Run(server.StartServer, cancellationToken)
                    .ConfigureAwait(false);
                return server;
            }
            catch (SocketException)
                when (attempt < StartAttemptCount)
            {
                await CleanupServerAsync(server).ConfigureAwait(false);
                await Task.Delay(
                        StartRetryDelay,
                        cancellationToken)
                    .ConfigureAwait(false);
            }
            catch
            {
                await CleanupServerAsync(server).ConfigureAwait(false);
                throw;
            }
        }

        throw new InvalidOperationException(
            "Socket 服务端启动重试次数已耗尽。");
    }

    private void PollClientStates(SocketServer server)
    {
        if (ClientArrayField?.GetValue(server) is not Array clientArray)
        {
            throw new InvalidOperationException(
                "旧 MYSocket.SocketServer.ClientArr 字段不可用。");
        }

        EnsureClientStateCapacity(clientArray.Length);
        var now = DateTimeOffset.Now;

        for (var index = 0; index < clientArray.Length; index++)
        {
            var client = clientArray.GetValue(index) as SocketClient;
            var isConnected = client?.isUse == true;
            var remoteEndPoint = _clientAddresses[index];

            if (isConnected && client is not null)
            {
                remoteEndPoint = TryGetRemoteEndPoint(client)
                    ?? "无法获取地址";
            }

            remoteEndPoint ??= "无法获取地址";
            var wasConnected = _clientStates[index];

            if (wasConnected == isConnected)
            {
                continue;
            }

            _clientStates[index] = isConnected;
            _clientAddresses[index] = remoteEndPoint;

            InvokeSafely(
                ClientConnectionChanged,
                new SocketClientConnectionChangedEventArgs(
                    index,
                    remoteEndPoint,
                    isConnected,
                    now),
                "Socket 客户端连接状态通知处理异常。");
        }
    }

    private void EnsureClientStateCapacity(int capacity)
    {
        if (_clientStates.Length >= capacity)
        {
            return;
        }

        Array.Resize(ref _clientStates, capacity);
        Array.Resize(ref _clientAddresses, capacity);
    }

    private static string? TryGetRemoteEndPoint(SocketClient client)
    {
        try
        {
            return client.GetAdress();
        }
        catch
        {
            return null;
        }
    }

    private void OnLegacyDataReceived(SocketTransferDataKit data)
    {
        InvokeSafely(
            DataReceived,
            new SocketDataReceivedEventArgs(
                data,
                DateTimeOffset.Now),
            "Socket 数据接收回调处理异常。");
    }

    private void OnLegacyMessage(SocketMsgCallBackEventArgs eventArgs)
    {
        var message = new SocketServerMessageEventArgs(
            eventArgs.type,
            eventArgs.level,
            eventArgs.describe,
            eventArgs.source,
            eventArgs.time);
        LogLegacyMessage(message);

        InvokeSafely(
            MessageReceived,
            message,
            "Socket 服务端消息通知处理异常。");
    }

    private void LogLegacyMessage(SocketServerMessageEventArgs message)
    {
        var description = message.Description ?? string.Empty;
        var source = string.IsNullOrWhiteSpace(message.Source)
            ? "Socket服务器"
            : message.Source;

        try
        {
            switch (message.Level)
            {
                case MessageLevelInfo:
                    _logService.Info(description, source);
                    break;

                case MessageLevelAlarm:
                    _logService.Alarm(description, source);
                    break;

                default:
                    _logService.Error(description, source);
                    break;
            }
        }
        catch
        {
        }
    }

    private IReadOnlyList<SocketClientConnectionChangedEventArgs>
        CreateDisconnectedEvents()
    {
        var results =
            new List<SocketClientConnectionChangedEventArgs>();
        var now = DateTimeOffset.Now;

        for (var index = 0; index < _clientStates.Length; index++)
        {
            if (!_clientStates[index])
            {
                continue;
            }

            results.Add(new SocketClientConnectionChangedEventArgs(
                index,
                _clientAddresses[index] ?? "无法获取地址",
                isConnected: false,
                now));
        }

        return results;
    }

    private void PublishDisconnectedEvents(
        IEnumerable<SocketClientConnectionChangedEventArgs> events)
    {
        foreach (var eventArgs in events)
        {
            InvokeSafely(
                ClientConnectionChanged,
                eventArgs,
                "Socket 客户端断开通知处理异常。");
        }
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

    private async Task CleanupServerAsync(SocketServer server)
    {
        try
        {
            await Task.Run(server.Close, CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            SafeLogError("清理 Socket 服务端失败。", exception);
        }
        finally
        {
            ForceCloseLegacyResources(server);
        }

        DetachServerEvents(server);
    }

    private void ForceCloseLegacyResources(SocketServer server)
    {
        if (ClientArrayField?.GetValue(server) is Array clientArray)
        {
            for (var index = 0; index < clientArray.Length; index++)
            {
                if (clientArray.GetValue(index) is not SocketClient client)
                {
                    continue;
                }

                try
                {
                    client.Close();
                }
                catch
                {
                }

                var socket = client.socket;
                client.socket = null!;
                client.isUse = false;

                try
                {
                    socket?.Dispose();
                }
                catch
                {
                }
            }
        }

        if (ServerSocketField?.GetValue(server)
            is not global::System.Net.Sockets.Socket listenerSocket)
        {
            return;
        }

        ServerSocketField.SetValue(server, null);

        try
        {
            listenerSocket.Close();
        }
        catch
        {
        }

        try
        {
            listenerSocket.Dispose();
        }
        catch
        {
        }
    }

    private void DetachServerEvents(SocketServer server)
    {
        server.eventReceiveData -= OnLegacyDataReceived;
        server.SocketMsgCallBackEvent -= OnLegacyMessage;
    }

    private void SafeLogInfo(string message)
    {
        try
        {
            _logService.Info(message, nameof(LegacySocketServerService));
        }
        catch
        {
        }
    }

    private void SafeLogAlarm(string message)
    {
        try
        {
            _logService.Alarm(
                message,
                nameof(LegacySocketServerService));
        }
        catch
        {
        }
    }

    private void SafeLogError(string message)
    {
        try
        {
            _logService.Error(
                message,
                nameof(LegacySocketServerService));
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
                nameof(LegacySocketServerService));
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

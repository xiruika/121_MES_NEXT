using Mes121.Contracts.Logging;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 将旧 PLC.BaseCom 同步 API 隔离到后台任务，并保留旧连接语义。
/// </summary>
/// <remarks>
/// 旧驱动调用开始后无法安全强制中断，因此取消只能保证操作启动前生效，
/// 以及驱动返回后不再接受已经取消的操作；不会强制终止线程。
/// </remarks>
public sealed class LegacyPlcClient : IPlcClient
{
    private const int MessageLevelInfo = 1;
    private const int MessageLevelAlarm = 2;

    private readonly string _portName;
    private readonly PlcConnectionSettings _settings;
    private readonly ILogService _logService;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _operationGate = new(1, 1);

    private BaseCom? _client;
    private int _disposeRequested;

    /// <summary>
    /// 初始化旧 PLC 客户端封装。
    /// </summary>
    /// <param name="portName">旧项目中用于标识 Section 的端口名称。</param>
    /// <param name="settings">PLC 连接参数。</param>
    /// <param name="logService">统一日志服务。</param>
    /// <param name="timeProvider">时间提供器。</param>
    public LegacyPlcClient(
        string portName,
        PlcConnectionSettings settings,
        ILogService logService,
        TimeProvider? timeProvider = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(portName);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(logService);

        settings.Validate();

        _portName = portName;
        _settings = settings;
        _logService = logService;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public event EventHandler<PlcClientMessageEventArgs>? MessageReceived;

    /// <inheritdoc />
    public Task<bool> ConnectAsync(CancellationToken cancellationToken)
        => ExecuteExclusiveAsync(ConnectCore, cancellationToken);

    /// <inheritdoc />
    public Task<bool> ReconnectAsync(CancellationToken cancellationToken)
        => ExecuteExclusiveAsync(ReconnectCore, cancellationToken);

    /// <inheritdoc />
    public Task<bool> GetConnectedStateAsync(
        CancellationToken cancellationToken)
        => ExecuteExclusiveAsync(
            () => _client?.Connected ?? false,
            cancellationToken);

    /// <inheritdoc />
    public async Task DisconnectAsync(CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await Task.Run(DisconnectCore, CancellationToken.None)
                .ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeRequested, 1) != 0)
        {
            return;
        }

        await _operationGate.WaitAsync().ConfigureAwait(false);

        try
        {
            await Task.Run(DisconnectCore, CancellationToken.None)
                .ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
            _operationGate.Dispose();
        }
    }

    private async Task<bool> ExecuteExclusiveAsync(
        Func<bool> operation,
        CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            ThrowIfDisposeRequested();

            var result = await Task.Run(operation, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return result;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private bool ConnectCore()
    {
        ThrowIfDisposeRequested();

        if (_client is null)
        {
            _client = CreateClient();
            _client.MessageCallBackEvent += OnLegacyMessage;
        }
        else if (!_client.Connected)
        {
            // 保持旧 EndPort.Connect 对失联客户端先 Close 再 Connect 的行为。
            _client.Close();
        }

        return _client.Connected || _client.Connect();
    }

    private bool ReconnectCore()
    {
        ThrowIfDisposeRequested();
        return _client?.Reconnect() ?? false;
    }

    private void DisconnectCore()
    {
        var client = Interlocked.Exchange(ref _client, null);
        if (client is null)
        {
            return;
        }

        client.MessageCallBackEvent -= OnLegacyMessage;
        client.Close();
    }

    private BaseCom CreateClient()
    {
        var legacySettings = new EthernetStruct();
        legacySettings.Init();
        legacySettings.PlcType = (EPLCType)(int)_settings.PlcType;
        legacySettings.RemoteIP = _settings.RemoteIp;
        legacySettings.RemotePort = _settings.RemotePort;
        legacySettings.LocalIP = _settings.LocalIp;
        legacySettings.LocalPort = _settings.LocalPort;
        legacySettings.IsBindLocal = _settings.IsBindLocal;
        legacySettings.PingNum = _settings.PingNum;
        legacySettings.PingTimeOut = _settings.PingTimeout;

        return BaseCom.CreateInstance(_portName, legacySettings)
            ?? throw new InvalidOperationException(
                $"PLC 驱动未为端口 '{_portName}' 创建客户端。");
    }

    private void OnLegacyMessage(
        object sender,
        MessageCallBackEventArgs eventArgs)
    {
        var message = new PlcClientMessageEventArgs(
            eventArgs.type,
            eventArgs.level,
            eventArgs.describe,
            eventArgs.source,
            _timeProvider.GetUtcNow());

        try
        {
            MessageReceived?.Invoke(this, message);
        }
        catch (Exception exception)
        {
            SafeLogError(
                "PLC 消息通知处理失败。",
                exception,
                message.Source);
        }

        LogLegacyMessage(message);
    }

    private void LogLegacyMessage(PlcClientMessageEventArgs message)
    {
        var source = message.Source ?? _portName;
        var description = message.Description ?? string.Empty;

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
            // 日志服务异常不能反向打断 PLC 驱动回调。
        }
    }

    private void SafeLogError(
        string message,
        Exception exception,
        string? source)
    {
        try
        {
            _logService.Error(
                message,
                exception,
                string.IsNullOrWhiteSpace(source) ? _portName : source);
        }
        catch
        {
            // 异常日志失败时仍应允许连接生命周期继续。
        }
    }

    private void ThrowIfDisposeRequested()
    {
        ObjectDisposedException.ThrowIf(
            Volatile.Read(ref _disposeRequested) != 0,
            this);
    }
}

using Mes121.Contracts;
using Mes121.DevicePlugin.Logging;

namespace Mes121.DevicePlugin.Socket;

/// <summary>
/// 旧 MYSocket 设备服务端独立插件。
/// </summary>
public sealed class SocketPlugin : IPlugin
{
    private readonly object _stateSyncRoot = new();
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly PluginContextLogService _logService = new();

    private LegacySocketServerService? _socketServerService;

    /// <inheritdoc />
    public string Id => "device.socket";

    /// <inheritdoc />
    public string Name => "Socket 通讯插件";

    /// <inheritdoc />
    public bool AutoStart => true;

    /// <summary>
    /// 获取旧 Socket 服务端封装；初始化前为 null。
    /// </summary>
    public LegacySocketServerService? SocketServerService
    {
        get
        {
            lock (_stateSyncRoot)
            {
                return _socketServerService;
            }
        }
    }

    /// <inheritdoc />
    public void Initialize(IPluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        lock (_stateSyncRoot)
        {
            _logService.SetContext(context);
            _socketServerService ??=
                new LegacySocketServerService(_logService);
        }
    }

    /// <summary>
    /// 使用指定监听参数异步启动 Socket 服务端。
    /// </summary>
    public async Task<bool> StartSocketServerAsync(
        SocketServerOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var service = GetOrCreateSocketServerService();
        return await service.StartAsync(options, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// 从旧 ServerNet.xml 读取参数并异步启动 Socket 服务端。
    /// </summary>
    public async Task<bool> StartSocketServerAsync(
        string serverNetFilePath,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serverNetFilePath);
        cancellationToken.ThrowIfCancellationRequested();

        var options = await Task.Run(
                () => LegacyServerNetConfigurationReader.Read(
                    serverNetFilePath),
                cancellationToken)
            .ConfigureAwait(false);
        return await StartSocketServerAsync(options, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// 异步停止 Socket 服务端。
    /// </summary>
    public async Task StopSocketServerAsync(
        CancellationToken cancellationToken)
    {
        var service = SocketServerService;
        if (service is not null)
        {
            await service.StopAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var service = GetOrCreateSocketServerService();
        LogInfo(
            service.IsRunning
                ? "Socket 插件启动完成；Socket 服务端保持运行。"
                : "Socket 插件已启动；Socket 服务端尚未配置监听。");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync()
    {
        await _lifecycleGate.WaitAsync().ConfigureAwait(false);

        try
        {
            var service = SocketServerService;
            if (service is not null)
            {
                try
                {
                    await service.StopAsync(CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    LogError("Socket 服务端停止失败。", exception);
                    throw new AggregateException(
                        "Socket 插件停止未完成。",
                        exception);
                }
            }

            LogInfo("Socket 插件已停止。");
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private LegacySocketServerService GetOrCreateSocketServerService()
    {
        lock (_stateSyncRoot)
        {
            _socketServerService ??=
                new LegacySocketServerService(_logService);
            return _socketServerService;
        }
    }

    private void LogInfo(string message)
    {
        try
        {
            _logService.Info(message);
        }
        catch
        {
        }
    }

    private void LogError(string message, Exception exception)
    {
        try
        {
            _logService.Error(message, exception);
        }
        catch
        {
        }
    }
}

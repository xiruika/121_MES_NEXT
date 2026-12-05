using Mes121.Contracts;
using Mes121.DevicePlugin.Logging;
using Mes121.DevicePlugin.Plc;
using Mes121.DevicePlugin.Socket;

namespace Mes121.DevicePlugin;

/// <summary>
/// 设备通信插件的最小生命周期骨架。
/// </summary>
public sealed class DevicePlugin : IPlugin
{
    private readonly object _stateSyncRoot = new();
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly PluginContextLogService _plcLogService = new();

    private IPluginContext? _pluginContext;
    private PlcPortManager? _portManager;
    private LegacySocketServerService? _socketServerService;

    /// <inheritdoc />
    public string Id => "device.plugin";

    /// <inheritdoc />
    public string Name => "设备通讯插件";

    /// <summary>
    /// 设备通信需要在宿主启动后保持运行，因此默认自动启动。
    /// </summary>
    public bool AutoStart => true;

    /// <inheritdoc />
    public void Initialize(IPluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        lock (_stateSyncRoot)
        {
            _pluginContext = context;
            _plcLogService.SetContext(context);

            if (_portManager is null)
            {
                _portManager = CreatePortManager();
            }

            _socketServerService ??=
                new LegacySocketServerService(_plcLogService);
        }
    }

    /// <summary>
    /// 获取 PLC 端口管理服务；初始化前或创建失败时为 null。
    /// </summary>
    public PlcPortManager? PortManager
    {
        get
        {
            lock (_stateSyncRoot)
            {
                return _portManager;
            }
        }
    }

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

    /// <summary>
    /// 使用指定监听参数异步启动旧 Socket 服务端。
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
        LegacySocketServerService? service;
        lock (_stateSyncRoot)
        {
            service = _socketServerService;
        }

        if (service is not null)
        {
            await service.StopAsync(cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            PlcPortManager portManager;
            lock (_stateSyncRoot)
            {
                _portManager ??= CreatePortManager();
                portManager = _portManager;
            }

            var plcPortCount = portManager.GetStates().Count;

            try
            {
                if (plcPortCount == 0)
                {
                    LogInfo(
                        "设备通讯插件启动：未注册 PLC 端口，"
                        + "跳过 PLC 连接和轮询启动。");
                }
                else
                {
                    await portManager.StartAsync(cancellationToken)
                        .ConfigureAwait(false);
                }

                cancellationToken.ThrowIfCancellationRequested();
            }
            catch
            {
                var cleanupFailures = await StopServicesAsync()
                    .ConfigureAwait(false);

                if (cleanupFailures.Count == 0)
                {
                    LogInfo(
                        "设备通讯插件启动失败，已清理 PLC 和 Socket 资源。");
                }
                else
                {
                    LogError(
                        "设备通讯插件启动失败，且部分资源清理未完成。",
                        new AggregateException(
                            "设备通讯插件启动失败后的资源清理未完成。",
                            cleanupFailures));
                }

                throw;
            }

            var socketRunning =
                GetExistingSocketServerService()?.IsRunning == true;

            LogInfo(
                plcPortCount == 0
                    ? "设备通讯插件已启动；PLC 未启动，未注册端口。"
                    : $"设备通讯插件已启动；PLC 端口数：{plcPortCount}。");
            LogInfo(
                socketRunning
                    ? "设备通讯插件启动完成；Socket 服务端保持运行。"
                    : "设备通讯插件启动完成；Socket 服务端未配置或未启动。");
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <inheritdoc />
    public async Task StopAsync()
    {
        await _lifecycleGate.WaitAsync().ConfigureAwait(false);

        try
        {
            var stopFailures = await StopServicesAsync()
                .ConfigureAwait(false);

            if (stopFailures.Count > 0)
            {
                throw new AggregateException(
                    "设备通讯插件停止未完成。",
                    stopFailures);
            }

            LogInfo("设备通讯插件已停止。");
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private PlcPortManager CreatePortManager()
        => new(
            new LegacyPlcClientFactory(_plcLogService),
            _plcLogService);

    private LegacySocketServerService GetOrCreateSocketServerService()
    {
        lock (_stateSyncRoot)
        {
            _socketServerService ??=
                new LegacySocketServerService(_plcLogService);
            return _socketServerService;
        }
    }

    private LegacySocketServerService? GetExistingSocketServerService()
    {
        lock (_stateSyncRoot)
        {
            return _socketServerService;
        }
    }

    private async Task<IReadOnlyList<Exception>> StopServicesAsync()
    {
        PlcPortManager? portManager;
        LegacySocketServerService? socketServerService;

        lock (_stateSyncRoot)
        {
            portManager = _portManager;
            socketServerService = _socketServerService;
        }

        var stopTasks = new List<Task<Exception?>>(2);

        if (portManager is not null)
        {
            stopTasks.Add(
                StopServiceSafelyAsync(
                    "PLC 端口管理器",
                    () => portManager.StopAsync(CancellationToken.None)));
        }

        if (socketServerService is not null)
        {
            stopTasks.Add(
                StopServiceSafelyAsync(
                    "Socket 服务端",
                    () => socketServerService.StopAsync(
                        CancellationToken.None)));
        }

        if (stopTasks.Count == 0)
        {
            return [];
        }

        var results = await Task.WhenAll(stopTasks).ConfigureAwait(false);
        return results
            .OfType<Exception>()
            .ToArray();
    }

    private async Task<Exception?> StopServiceSafelyAsync(
        string serviceName,
        Func<Task> stopAction)
    {
        try
        {
            await stopAction().ConfigureAwait(false);
            return null;
        }
        catch (Exception exception)
        {
            LogError($"{serviceName}停止失败。", exception);
            return exception;
        }
    }

    private void LogInfo(string message)
    {
        try
        {
            _plcLogService.Info(message);
        }
        catch
        {
        }
    }

    private void LogError(string message, Exception exception)
    {
        try
        {
            _plcLogService.Error(message, exception);
        }
        catch
        {
        }
    }
}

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

            await portManager.StartAsync(cancellationToken)
                .ConfigureAwait(false);

            _pluginContext?.LogInfo(
                "设备通讯插件已启动；PLC 连接底座就绪，"
                + "Socket 服务端按配置启动。");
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
            PlcPortManager? portManager;
            LegacySocketServerService? socketServerService;

            lock (_stateSyncRoot)
            {
                portManager = _portManager;
                socketServerService = _socketServerService;
            }

            if (portManager is null && socketServerService is null)
            {
                return;
            }

            var portStopTask = portManager?.StopAsync(
                    CancellationToken.None)
                ?? Task.CompletedTask;
            var socketStopTask = socketServerService?.StopAsync(
                    CancellationToken.None)
                ?? Task.CompletedTask;

            await Task.WhenAll(portStopTask, socketStopTask)
                .ConfigureAwait(false);

            _pluginContext?.LogInfo("设备通讯插件已停止。");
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
}

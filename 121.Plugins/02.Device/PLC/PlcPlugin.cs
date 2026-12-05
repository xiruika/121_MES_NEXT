using Mes121.Contracts;
using Mes121.DevicePlugin.Logging;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// PLC 设备通讯插件。
/// </summary>
public sealed class PlcPlugin : IPlugin
{
    private readonly object _stateSyncRoot = new();
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly PluginContextLogService _logService = new();

    private PlcPortManager? _portManager;

    /// <inheritdoc />
    public string Id => "device.plc";

    /// <inheritdoc />
    public string Name => "PLC 通讯插件";

    /// <inheritdoc />
    public bool AutoStart => true;

    /// <summary>
    /// 获取 PLC 端口管理服务；初始化前为 null。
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

    /// <inheritdoc />
    public void Initialize(IPluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        lock (_stateSyncRoot)
        {
            _logService.SetContext(context);
            _portManager ??= new PlcPortManager(
                new LegacyPlcClientFactory(_logService),
                _logService);
        }
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _lifecycleGate.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var portManager = GetOrCreatePortManager();
            var portCount = portManager.GetStates().Count;

            if (portCount == 0)
            {
                LogInfo("PLC 插件启动：未注册 PLC 端口，跳过 PLC 连接和轮询启动。");
                cancellationToken.ThrowIfCancellationRequested();
            }
            else
            {
                await portManager.StartAsync(cancellationToken)
                    .ConfigureAwait(false);
            }

            LogInfo(
                portCount == 0
                    ? "PLC 插件已启动；未注册端口。"
                    : $"PLC 插件已启动；端口数：{portCount}。");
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
            var portManager = PortManager;
            if (portManager is not null)
            {
                try
                {
                    await portManager.StopAsync(CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    LogError("PLC 端口管理器停止失败。", exception);
                    throw new AggregateException(
                        "PLC 插件停止未完成。",
                        exception);
                }
            }

            LogInfo("PLC 插件已停止。");
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private PlcPortManager GetOrCreatePortManager()
    {
        lock (_stateSyncRoot)
        {
            _portManager ??= new PlcPortManager(
                new LegacyPlcClientFactory(_logService),
                _logService);
            return _portManager;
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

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
    private readonly IPlcClientFactory? _clientFactory;
    private readonly TimeProvider? _timeProvider;

    private PlcConfigurationService? _configurationService;
    private PlcPluginOptions? _configuration;
    private PlcRuntimeFactory? _runtimeFactory;
    private PlcPortManager? _portManager;

    /// <summary>
    /// 创建使用默认 PLC 客户端的插件实例。
    /// </summary>
    public PlcPlugin()
    {
    }

    /// <summary>
    /// 创建使用指定客户端工厂的插件实例。
    /// </summary>
    public PlcPlugin(
        IPlcClientFactory clientFactory,
        TimeProvider? timeProvider = null)
    {
        _clientFactory = clientFactory
            ?? throw new ArgumentNullException(nameof(clientFactory));
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public string Id => "device.plc";

    /// <inheritdoc />
    public string Name => "PLC 通讯插件";

    /// <inheritdoc />
    public bool AutoStart => true;

    /// <summary>
    /// 获取 PLC 端口管理服务；运行装配完成前为 null。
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
    /// 获取最近一次成功加载的 PLC 配置；尚未启动时为 null。
    /// </summary>
    public PlcPluginOptions? Configuration
    {
        get
        {
            lock (_stateSyncRoot)
            {
                return _configuration;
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
            _configurationService = new PlcConfigurationService(context);
            _configuration = null;
            _runtimeFactory = new PlcRuntimeFactory(
                _clientFactory
                    ?? new LegacyPlcClientFactory(_logService),
                _logService,
                _timeProvider);
        }
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _lifecycleGate.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        PlcPortManager? portManager = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var configuration = GetOrLoadConfiguration();
            if (!configuration.IsEnabled)
            {
                LogInfo("PLC 插件配置已禁用，跳过端口管理和轮询启动。");
                cancellationToken.ThrowIfCancellationRequested();
                return;
            }

            portManager = GetOrCreatePortManager(configuration);
            var unitCounts = ValidateAssembledRuntime(
                portManager,
                configuration);
            await portManager.StartAsync(cancellationToken)
                .ConfigureAwait(false);
            LogInfo(
                "PLC 插件已启动；"
                + $"Signal 实例：{unitCounts.Signal}; "
                + $"MES 实例：{unitCounts.Mes}; "
                + $"总实例：{unitCounts.Total}。");
        }
        catch (Exception exception)
        {
            LogError("PLC 插件启动失败，开始清理本次运行资源。", exception);
            if (portManager is not null)
            {
                try
                {
                    await DisposePortManagerAsync(portManager)
                        .ConfigureAwait(false);
                }
                catch (Exception cleanupException)
                {
                    var failure = new AggregateException(
                        "PLC 插件启动失败，且本次运行资源清理未完成。",
                        exception,
                        cleanupException);
                    LogError("PLC 插件启动失败后的清理未完成。", failure);
                    throw failure;
                }
            }

            throw;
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
            var portManager = GetPortManagerSnapshot();
            if (portManager is not null)
            {
                try
                {
                    await DisposePortManagerAsync(portManager)
                        .ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    LogError("PLC 端口管理器停止和资源释放失败。", exception);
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

    private PlcPortManager GetOrCreatePortManager(
        PlcPluginOptions configuration)
    {
        lock (_stateSyncRoot)
        {
            if (_portManager is null)
            {
                var runtimeFactory = _runtimeFactory
                    ?? throw new InvalidOperationException(
                        "PLC 插件启动前尚未完成初始化。");
                _portManager = runtimeFactory.Create(configuration);
            }

            return _portManager;
        }
    }

    private PlcPortManager? GetPortManagerSnapshot()
    {
        lock (_stateSyncRoot)
        {
            return _portManager;
        }
    }

    private async Task DisposePortManagerAsync(
        PlcPortManager portManager)
    {
        try
        {
            await portManager.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            lock (_stateSyncRoot)
            {
                if (ReferenceEquals(_portManager, portManager))
                {
                    _portManager = null;
                }
            }
        }
    }

    private static (int Signal, int Mes, int Total)
        ValidateAssembledRuntime(
            PlcPortManager portManager,
            PlcPluginOptions configuration)
    {
        var portCount = portManager.GetStates().Count;
        if (portCount != 2)
        {
            throw new InvalidOperationException(
                "PLC 运行装配要求 Signal 和 MES 两个端口，"
                + $"实际注册 {portCount} 个。");
        }

        var signalOptions = configuration.SignalPort
            ?? throw new InvalidOperationException(
                "PLC 配置缺少 SignalPort。");
        var mesOptions = configuration.MesPort
            ?? throw new InvalidOperationException(
                "PLC 配置缺少 MesPort。");
        var signalPort = portManager.GetPort(
            signalOptions.PortOptions.Name);
        var mesPort = portManager.GetPort(
            mesOptions.PortOptions.Name);

        if (signalPort.Kind != PlcPortKind.Signal)
        {
            throw new InvalidOperationException(
                $"PLC 端口 '{signalPort.Name}' 的类型不是 Signal。");
        }

        if (mesPort.Kind != PlcPortKind.Mes)
        {
            throw new InvalidOperationException(
                $"PLC 端口 '{mesPort.Name}' 的类型不是 MES。");
        }

        var expectedSignalCount =
            CountEnabledSignalUnits(signalOptions);
        var expectedMesCount =
            CountEnabledMesUnits(mesOptions);
        var actualSignalCount = signalPort.CommunicationUnits.Count;
        var actualMesCount = mesPort.CommunicationUnits.Count;
        if (actualSignalCount != expectedSignalCount)
        {
            throw new InvalidOperationException(
                $"PLC Signal 端口通讯单元数量错误："
                + $"期望 {expectedSignalCount}，"
                + $"实际 {actualSignalCount}。");
        }

        if (actualMesCount != expectedMesCount)
        {
            throw new InvalidOperationException(
                $"PLC MES 端口通讯单元数量错误："
                + $"期望 {expectedMesCount}，"
                + $"实际 {actualMesCount}。");
        }

        var allUnits = signalPort.CommunicationUnits
            .Concat(mesPort.CommunicationUnits)
            .ToArray();
        var unitKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var unit in allUnits)
        {
            if (!unitKeys.Add(unit.Key))
            {
                throw new InvalidOperationException(
                    $"PLC 运行装配存在重复通讯单元 Key：'{unit.Key}'。");
            }
        }

        return (
            actualSignalCount,
            actualMesCount,
            actualSignalCount + actualMesCount);
    }

    private static int CountEnabledSignalUnits(
        PlcSignalPortOptions options)
    {
        var count = options.ScanSignals.Count(unit => unit.IsEnabled)
            + options.CompInstalls.Count(unit => unit.IsEnabled);
        if (options.HeartBeat.IsEnabled)
        {
            count++;
        }

        if (options.AcqSignal.IsEnabled)
        {
            count++;
        }

        if (options.LimitVerify.IsEnabled)
        {
            count++;
        }

        if (options.ObtainProcPar.IsEnabled)
        {
            count++;
        }

        return count;
    }

    private static int CountEnabledMesUnits(
        PlcMesPortOptions options)
    {
        var count = options.ReadMDatas.Count(unit => unit.IsEnabled);
        if (options.CodeReplace.IsEnabled)
        {
            count++;
        }

        if (options.EquipState.IsEnabled)
        {
            count++;
        }

        return count;
    }

    private PlcPluginOptions GetOrLoadConfiguration()
    {
        lock (_stateSyncRoot)
        {
            if (_configuration is not null)
            {
                return _configuration;
            }

            var configurationService = _configurationService
                ?? throw new InvalidOperationException(
                    "PLC 插件启动前尚未完成初始化。");
            _configuration = configurationService.Load();
            return _configuration;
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

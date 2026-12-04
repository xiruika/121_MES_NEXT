using Mes121.App.Services.Plugins;
using Mes121.App.ViewModels;
using Mes121.Contracts;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;

namespace Mes121.App.Services;

/// <summary>
/// 协调应用启动时的基础服务、插件加载、自动启动和退出关停。
/// </summary>
internal sealed class AppStartupService : IDisposable
{
    internal static readonly TimeSpan DefaultShutdownTimeout =
        TimeSpan.FromSeconds(10);

    private readonly object _stateSyncRoot = new();
    private readonly ILogService _logService;
    private readonly IConfigService? _configuredConfigService;
    private readonly Func<IPluginContext, IConfigService, PluginManager> _pluginManagerFactory;
    private readonly CancellationTokenSource _autoStartCancellation = new();
    private readonly TimeSpan _shutdownTimeout;

    private IConfigService? _configService;
    private PluginManager? _pluginManager;
    private Task _autoStartTask = Task.CompletedTask;
    private Task? _stopTask;
    private StartupState _startupState;
    private bool _autoStartWasStarted;
    private bool _stopRequested;
    private int _isDisposed;

    internal AppStartupService(
        ILogService logService,
        string? pluginsDirectory = null,
        IConfigService? configService = null,
        Func<IPluginContext, IConfigService, PluginManager>? pluginManagerFactory = null,
        TimeSpan? shutdownTimeout = null)
    {
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
        _configuredConfigService = configService;
        _pluginManagerFactory = pluginManagerFactory
            ?? ((pluginContext, resolvedConfigService) => new PluginManager(
                _logService,
                pluginsDirectory,
                pluginContext,
                resolvedConfigService));

        var resolvedShutdownTimeout = shutdownTimeout ?? DefaultShutdownTimeout;
        if (resolvedShutdownTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(shutdownTimeout),
                resolvedShutdownTimeout,
                "插件停止等待超时必须大于零。");
        }

        _shutdownTimeout = resolvedShutdownTimeout;
    }

    /// <summary>
    /// 创建基础服务并加载插件。
    /// </summary>
    public void Start()
    {
        lock (_stateSyncRoot)
        {
            ThrowIfDisposed();

            if (_startupState == StartupState.Started)
            {
                throw new InvalidOperationException("应用启动服务已经启动。");
            }

            if (_startupState == StartupState.Starting)
            {
                throw new InvalidOperationException("应用启动服务正在启动。");
            }

            if (_stopRequested)
            {
                throw new InvalidOperationException("应用启动服务已经请求停止，不能再次启动。");
            }

            _startupState = StartupState.Starting;
        }

        IConfigService? configService = null;
        PluginManager? pluginManager = null;

        try
        {
            configService = _configuredConfigService ?? new ConfigService(_logService);
            var pluginContext = new PluginContext(
                _logService,
                configService);
            pluginManager = _pluginManagerFactory(
                pluginContext,
                configService);
            pluginManager.LoadPlugins();

            lock (_stateSyncRoot)
            {
                ThrowIfDisposed();

                if (_stopRequested)
                {
                    throw new InvalidOperationException(
                        "应用启动服务在启动过程中收到了停止请求。");
                }

                _configService = configService;
                _pluginManager = pluginManager;
                _startupState = StartupState.Started;
            }
        }
        catch
        {
            try
            {
                pluginManager?.StopAllPluginsAsync().GetAwaiter().GetResult();
            }
            catch (Exception cleanupException)
            {
                _logService.Error(
                    "应用启动失败后清理已加载插件资源时发生异常。",
                    cleanupException);
            }

            lock (_stateSyncRoot)
            {
                _configService = null;
                _pluginManager = null;

                if (_startupState == StartupState.Starting)
                {
                    _startupState = StartupState.NotStarted;
                }
            }

            throw;
        }
    }

    /// <summary>
    /// 启动后台自动启动批次。
    /// </summary>
    public void StartAutoStartPlugins()
    {
        lock (_stateSyncRoot)
        {
            ThrowIfDisposed();

            if (_startupState != StartupState.Started || _pluginManager is null)
            {
                throw new InvalidOperationException("应用启动服务尚未启动。");
            }

            if (_stopRequested)
            {
                _logService.Info("应用正在停止，忽略插件自动启动请求。");
                return;
            }

            if (_autoStartWasStarted)
            {
                _logService.Info("插件自动启动批次已经启动，忽略重复请求。");
                return;
            }

            _autoStartWasStarted = true;
            _autoStartTask = RunAutoStartPluginsAsync(
                _pluginManager,
                _autoStartCancellation.Token);
        }
    }

    /// <summary>
    /// 创建主窗口 ViewModel。
    /// </summary>
    public MainWindowViewModel CreateMainWindowViewModel()
    {
        PluginManager pluginManager;
        IConfigService configService;

        lock (_stateSyncRoot)
        {
            ThrowIfDisposed();

            if (_startupState != StartupState.Started
                || _pluginManager is null
                || _configService is null
                || _stopRequested)
            {
                throw new InvalidOperationException("应用启动服务尚未启动或正在停止。");
            }

            pluginManager = _pluginManager;
            configService = _configService;
        }

        IPluginService pluginService = pluginManager;
        return new MainWindowViewModel(
            pluginService,
            _logService,
            configService);
    }

    /// <summary>
    /// 取消自动启动并停止全部插件。
    /// </summary>
    public Task StopAsync()
    {
        lock (_stateSyncRoot)
        {
            if (_stopTask is not null)
            {
                return _stopTask;
            }

            _stopRequested = true;
            _startupState = StartupState.Stopped;
            _stopTask = StopCoreAsync(
                _autoStartTask,
                _pluginManager,
                _autoStartCancellation);
            return _stopTask;
        }
    }

    public void Dispose()
    {
        CancellationTokenSource autoStartCancellation;

        lock (_stateSyncRoot)
        {
            if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
            {
                return;
            }

            _stopRequested = true;
            _startupState = StartupState.Stopped;
            autoStartCancellation = _autoStartCancellation;
        }

        try
        {
            autoStartCancellation.Cancel();
        }
        catch (Exception exception)
        {
            _logService.Error(
                "释放应用启动服务时取消自动启动任务失败。",
                exception);
        }
        finally
        {
            autoStartCancellation.Dispose();
        }
    }

    internal bool IsStarted
    {
        get
        {
            lock (_stateSyncRoot)
            {
                return _startupState == StartupState.Started;
            }
        }
    }

    internal IPluginService? PluginService
    {
        get
        {
            lock (_stateSyncRoot)
            {
                return _pluginManager;
            }
        }
    }

    private async Task StopCoreAsync(
        Task autoStartTask,
        PluginManager? pluginManager,
        CancellationTokenSource autoStartCancellation)
    {
        // OnExit cannot be asynchronous. Yield before cancelling callbacks and
        // stopping plugins so synchronous waiting on the UI thread cannot deadlock.
        await Task.CompletedTask
            .ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

        try
        {
            autoStartCancellation.Cancel();
        }
        catch (Exception exception)
        {
            _logService.Error(
                "停止应用时取消插件自动启动批次失败。",
                exception);
        }

        try
        {
            await autoStartTask.ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logService.Error("等待插件自动启动结束时失败。", exception);
        }

        if (pluginManager is null)
        {
            return;
        }

        await Task.CompletedTask
            .ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

        var stopAllTask = pluginManager.StopAllPluginsAsync();
        try
        {
            await stopAllTask
                .WaitAsync(_shutdownTimeout)
                .ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _logService.Error(
                $"退出时等待插件停止超时（上限 {_shutdownTimeout.TotalSeconds:0.###} 秒）。"
                + $"仍未停止的插件：{GetUnfinishedPluginDescription(pluginManager)}。"
                + "宿主结束退出等待；未完成的停止任务不会被取消，"
                + "插件状态保持为停止任务当前的实际状态。");
        }
        catch (Exception exception)
        {
            _logService.Error("退出时停止全部插件失败。", exception);
        }
    }

    private static string GetUnfinishedPluginDescription(
        PluginManager pluginManager)
    {
        var unfinishedPlugins = pluginManager
            .GetAllPluginStatuses()
            .Where(status => status.Value is PluginStatus.Starting
                or PluginStatus.Running
                or PluginStatus.Stopping)
            .OrderBy(status => status.Key, StringComparer.OrdinalIgnoreCase)
            .Select(status => $"{status.Key}({status.Value})")
            .ToArray();

        return unfinishedPlugins.Length == 0
            ? "无"
            : string.Join("、", unfinishedPlugins);
    }

    private async Task RunAutoStartPluginsAsync(
        PluginManager pluginManager,
        CancellationToken cancellationToken)
    {
        try
        {
            await pluginManager
                .StartAutoStartPluginsAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logService.Error("插件自动启动流程发生未处理异常。", exception);
        }
    }

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _isDisposed) != 0)
        {
            throw new ObjectDisposedException(nameof(AppStartupService));
        }
    }

    private enum StartupState
    {
        NotStarted,
        Starting,
        Started,
        Stopped
    }
}

using System.Diagnostics;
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
    private Task? _autoStartCancellationRunTask;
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
            _logService.Info(
                "应用启动服务开始初始化：配置服务优先于插件加载。");

            configService = _configuredConfigService ?? new ConfigService(_logService);
            _logService.Info(
                $"配置服务已初始化：{configService.GetType().Name}。");

            var pluginContext = new PluginContext(
                _logService,
                configService);
            pluginManager = _pluginManagerFactory(
                pluginContext,
                configService);
            _logService.Info("插件管理器已创建，开始加载插件。");
            pluginManager.LoadPlugins();
            _logService.Info("插件加载阶段已完成。");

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

            _logService.Info("应用启动服务启动完成。");
        }
        catch
        {
            if (pluginManager is not null)
            {
                StopPluginsAfterStartupFailure(pluginManager);
            }

            lock (_stateSyncRoot)
            {
                _configService = null;
                _pluginManager = null;

                if (_startupState is StartupState.Starting or StartupState.Started)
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
            var stopwatch = Stopwatch.StartNew();
            var cancellationTask = EnsureAutoStartCancellationStartedLocked();
            _logService.Info(
                "应用启动服务收到停止请求，开始取消后台任务并停止插件。");
            _stopTask = StopCoreAsync(
                cancellationTask,
                _autoStartTask,
                _pluginManager,
                stopwatch);
            return _stopTask;
        }
    }

    public void Dispose()
    {
        CancellationTokenSource autoStartCancellation;
        Task autoStartCancellationRunTask;
        Task autoStartTask;
        Task? stopTask;

        lock (_stateSyncRoot)
        {
            if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
            {
                return;
            }

            _stopRequested = true;
            _startupState = StartupState.Stopped;
            autoStartCancellation = _autoStartCancellation;
            autoStartCancellationRunTask =
                EnsureAutoStartCancellationStartedLocked();
            autoStartTask = _autoStartTask;
            stopTask = _stopTask;
        }

        // 超时退出后自动启动任务或取消回调可能仍在运行。只有确认这些任务
        // 都已经结束后，才能释放取消令牌源。
        var completion = stopTask is null
            ? Task.WhenAll(autoStartTask, autoStartCancellationRunTask)
            : Task.WhenAll(
                autoStartTask,
                autoStartCancellationRunTask,
                stopTask);

        if (completion.IsCompleted)
        {
            autoStartCancellation.Dispose();
            return;
        }

        _ = completion.ContinueWith(
            _ => autoStartCancellation.Dispose(),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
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
        Task autoStartCancellationTask,
        Task autoStartTask,
        PluginManager? pluginManager,
        Stopwatch stopwatch)
    {
        // OnExit cannot be asynchronous. Yield before starting plugin stop tasks
        // so synchronous waiting on the UI thread cannot deadlock.
        await Task.CompletedTask
            .ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

        // 在独立任务中立即启动全部插件的停止流程，避免某个插件在
        // StopAsync 中同步阻塞时阻止退出协调器进入超时等待。
        var stopAllTask = pluginManager is null
            ? null
            : Task.Run(pluginManager.StopAllPluginsAsync);

        var cancellationCompleted = await WaitForTaskAsync(
                autoStartCancellationTask,
                stopwatch,
                "取消自动启动任务")
            .ConfigureAwait(false);

        var autoStartCompleted = await WaitForTaskAsync(
                autoStartTask,
                stopwatch,
                "自动启动任务")
            .ConfigureAwait(false);

        var stopAllCompleted = true;
        if (stopAllTask is not null)
        {
            stopAllCompleted = await WaitForTaskAsync(
                    stopAllTask,
                    stopwatch,
                    "插件停止任务")
                .ConfigureAwait(false);
        }

        if (!cancellationCompleted
            || !autoStartCompleted
            || !stopAllCompleted)
        {
            LogShutdownTimeout(
                cancellationCompleted,
                autoStartCompleted,
                stopAllCompleted,
                pluginManager);
        }
        else
        {
            _logService.Info(
                "应用启动服务停止流程完成：所有停止任务均已结束。");
        }

        if (!cancellationCompleted)
        {
            ObserveLateTask(
                autoStartCancellationTask,
                "取消自动启动任务");
        }

        if (!autoStartCompleted)
        {
            ObserveLateTask(autoStartTask, "自动启动任务");
        }

        if (stopAllTask is not null && !stopAllCompleted)
        {
            ObserveLateTask(stopAllTask, "插件停止任务");
        }
    }

    private void StopPluginsAfterStartupFailure(PluginManager pluginManager)
    {
        var stopAllTask = Task.Run(pluginManager.StopAllPluginsAsync);

        try
        {
            stopAllTask
                .WaitAsync(_shutdownTimeout)
                .GetAwaiter()
                .GetResult();
            _logService.Info("应用启动失败后的插件清理已完成。");
        }
        catch (TimeoutException)
        {
            _logService.Error(
                $"应用启动失败后等待插件停止超时"
                + $"（{_shutdownTimeout.TotalSeconds:0.###} 秒）。");
            ObserveLateTask(stopAllTask, "启动失败后的插件清理任务");
        }
        catch (Exception exception)
        {
            _logService.Error(
                "应用启动失败后清理已加载插件资源时发生异常。",
                exception);
        }
    }

    private async Task<bool> WaitForTaskAsync(
        Task task,
        Stopwatch stopwatch,
        string description)
    {
        var remaining = _shutdownTimeout - stopwatch.Elapsed;
        if (remaining <= TimeSpan.Zero)
        {
            LogTaskFailureIfNeeded(task, description);
            return task.IsCompleted;
        }

        try
        {
            await task.WaitAsync(remaining).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            LogTaskFailureIfNeeded(task, description);
            return task.IsCompleted;
        }
        catch (Exception exception)
        {
            _logService.Error($"{description}执行失败。", exception);
            return true;
        }
    }

    private void LogShutdownTimeout(
        bool cancellationCompleted,
        bool autoStartCompleted,
        bool stopAllCompleted,
        PluginManager? pluginManager)
    {
        var statuses = pluginManager?.GetAllPluginStatuses()
            ?? new Dictionary<string, PluginStatus>();

        _logService.Error(
            $"退出等待超时（总预算 {_shutdownTimeout.TotalSeconds:0.###} 秒）。"
            + $"取消自动启动任务尚未结束："
            + $"{(cancellationCompleted ? "否" : "是")}；"
            + $"自动启动任务尚未结束：{(!autoStartCompleted ? "是" : "否")}；"
            + $"插件停止任务尚未结束：{(!stopAllCompleted ? "是" : "否")}；"
            + $"仍处于 Starting 的插件："
            + $"{FormatPluginsByStatus(statuses, PluginStatus.Starting)}；"
            + $"仍处于 Running 的插件："
            + $"{FormatPluginsByStatus(statuses, PluginStatus.Running)}；"
            + $"仍处于 Stopping 的插件："
            + $"{FormatPluginsByStatus(statuses, PluginStatus.Stopping)}。"
            + "宿主结束退出等待；未完成的停止任务不会被取消，"
            + "插件状态保持为停止任务当前的实际状态。");
    }

    private Task EnsureAutoStartCancellationStartedLocked()
    {
        if (_autoStartCancellationRunTask is not null)
        {
            return _autoStartCancellationRunTask;
        }

        _autoStartCancellationRunTask = Task.Run(
            () => CancelAutoStart(_autoStartCancellation));
        return _autoStartCancellationRunTask;
    }

    private void CancelAutoStart(
        CancellationTokenSource autoStartCancellation)
    {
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
    }

    private static string FormatPluginsByStatus(
        IReadOnlyDictionary<string, PluginStatus> statuses,
        PluginStatus status)
    {
        var pluginIds = statuses
            .Where(item => item.Value == status)
            .Select(item => item.Key)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return pluginIds.Length == 0
            ? "无"
            : string.Join("、", pluginIds);
    }

    private void ObserveLateTask(Task task, string description)
    {
        _ = task.ContinueWith(
            completedTask =>
            {
                if (completedTask.IsFaulted)
                {
                    _logService.Error(
                        $"{description}在退出等待超时后失败。",
                        completedTask.Exception!);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void LogTaskFailureIfNeeded(Task task, string description)
    {
        if (task.IsFaulted)
        {
            _logService.Error(
                $"{description}执行失败。",
                task.Exception!);
        }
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

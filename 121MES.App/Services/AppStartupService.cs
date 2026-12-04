using Mes121.App.Services.Plugins;
using Mes121.App.ViewModels;
using Mes121.Contracts;
using Mes121.Contracts.Logging;

namespace Mes121.App.Services;

/// <summary>
/// 协调应用启动时的基础服务、插件加载、自动启动和退出关停。
/// </summary>
internal sealed class AppStartupService : IDisposable
{
    private readonly FileLogService _logService;
    private readonly CancellationTokenSource _autoStartCancellation = new();

    private ConfigService? _configService;
    private PluginManager? _pluginManager;
    private Task _autoStartTask = Task.CompletedTask;
    private int _autoStartWasStarted;

    public AppStartupService(FileLogService logService)
    {
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
    }

    /// <summary>
    /// 创建基础服务并加载插件。
    /// </summary>
    public void Start()
    {
        if (_pluginManager is not null)
        {
            throw new InvalidOperationException("应用启动服务已经启动。");
        }

        _configService = new ConfigService(_logService);
        var pluginContext = new PluginContext(
            _logService,
            _configService);
        _pluginManager = new PluginManager(
            _logService,
            pluginContext: pluginContext,
            configService: _configService);
        _pluginManager.LoadPlugins();
    }

    /// <summary>
    /// 启动后台自动启动批次。
    /// </summary>
    public void StartAutoStartPlugins()
    {
        if (_pluginManager is null)
        {
            throw new InvalidOperationException("应用启动服务尚未启动。");
        }

        if (Interlocked.Exchange(ref _autoStartWasStarted, 1) != 0)
        {
            return;
        }

        _autoStartTask = RunAutoStartPluginsAsync(
            _pluginManager,
            _autoStartCancellation.Token);
    }

    /// <summary>
    /// 创建主窗口 ViewModel。
    /// </summary>
    public MainWindowViewModel CreateMainWindowViewModel()
    {
        if (_pluginManager is null || _configService is null)
        {
            throw new InvalidOperationException("应用启动服务尚未启动。");
        }

        IPluginService pluginService = _pluginManager;
        return new MainWindowViewModel(
            pluginService,
            _logService,
            _configService);
    }

    /// <summary>
    /// 取消自动启动并停止全部插件。
    /// </summary>
    public async Task StopAsync()
    {
        _autoStartCancellation.Cancel();

        try
        {
            await _autoStartTask.ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logService.Error("等待插件自动启动结束时失败。", exception);
        }

        if (_pluginManager is not null)
        {
            await _pluginManager.StopAllPluginsAsync().ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        _autoStartCancellation.Dispose();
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
}

using System.Windows;
using Mes121.App.Services;
using Mes121.App.ViewModels;
using Mes121.App.Views;

namespace Mes121.App;

public partial class App : Application
{
    private readonly FileLogService _logService = new();
    private ConfigService? _configService;
    private PluginManager? _pluginManager;
    private CancellationTokenSource? _autoStartCancellation;
    private Task _autoStartTask = Task.CompletedTask;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 首次启动时创建 Config 目录，配置在读取时从磁盘加载。
        var configService = new ConfigService(_logService);
        _configService = configService;

        var pluginContext = new PluginContext(_logService, configService);
        var pluginManager = new PluginManager(
            _logService,
            pluginContext: pluginContext,
            configService: configService);
        _pluginManager = pluginManager;
        pluginManager.LoadPlugins();

        var mainWindow = new MainWindow
        {
            DataContext = new MainWindowViewModel(
                pluginManager,
                _logService,
                configService)
        };

        MainWindow = mainWindow;
        mainWindow.Show();

        _autoStartCancellation = new CancellationTokenSource();
        _autoStartTask = RunAutoStartPluginsAsync(
            pluginManager,
            _autoStartCancellation.Token);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            Task.Run(StopPluginsForShutdownAsync).GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            _logService.Error("程序退出时停止插件失败。", exception);
        }

        _autoStartCancellation?.Dispose();
        _logService.Dispose();
        base.OnExit(e);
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

    private async Task StopPluginsForShutdownAsync()
    {
        _autoStartCancellation?.Cancel();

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
}

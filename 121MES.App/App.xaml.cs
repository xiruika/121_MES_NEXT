using System.Windows;
using Mes121.App.Services;
using Mes121.App.ViewModels;
using Mes121.App.Views;

namespace Mes121.App;

public partial class App : Application
{
    private readonly FileLogService _logService = new();
    private ConfigService? _configService;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 首次启动时创建 Config 目录，配置在读取时从磁盘加载。
        var configService = new ConfigService(_logService);
        _configService = configService;

        var pluginManager = new PluginManager(_logService);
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
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _logService.Dispose();
        base.OnExit(e);
    }
}

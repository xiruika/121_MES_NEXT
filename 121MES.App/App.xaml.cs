using System.Windows;
using Mes121.App.Services;
using Mes121.App.Views;

namespace Mes121.App;

public partial class App : Application
{
    private readonly FileLogService _logService = new();
    private AppStartupService? _startupService;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _startupService = new AppStartupService(_logService);
        _startupService.Start();
        var mainWindow = new MainWindow
        {
            DataContext = _startupService.CreateMainWindowViewModel()
        };

        MainWindow = mainWindow;
        mainWindow.Show();
        _startupService.StartAutoStartPlugins();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            if (_startupService is not null)
            {
                Task.Run(_startupService.StopAsync).GetAwaiter().GetResult();
            }
        }
        catch (Exception exception)
        {
            _logService.Error("程序退出时停止插件失败。", exception);
        }
        finally
        {
            _startupService?.Dispose();
            _logService.Dispose();
            base.OnExit(e);
        }
    }
}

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
        try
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
        catch (Exception exception)
        {
            HandleStartupFailure(exception);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            if (_startupService is not null)
            {
                // OnExit is synchronous; StopAsync moves plugin teardown off the
                // UI context and bounds the plugin stop wait with the host
                // shutdown timeout, so this call cannot wait forever.
                _startupService.StopAsync().GetAwaiter().GetResult();
            }
        }
        catch (Exception exception)
        {
            _logService.Error("程序退出时停止插件失败。", exception);
        }
        finally
        {
            try
            {
                _startupService?.Dispose();
            }
            catch (Exception exception)
            {
                _logService.Error("释放应用启动服务时发生异常。", exception);
            }

            try
            {
                base.OnExit(e);
            }
            catch (Exception exception)
            {
                _logService.Error("执行应用退出基类逻辑时发生异常。", exception);
            }
            finally
            {
                _logService.Dispose();
            }
        }
    }

    private void HandleStartupFailure(Exception exception)
    {
        _logService.Error("应用程序启动失败，准备关闭。", exception);

        try
        {
            _startupService?
                .StopAsync()
                .GetAwaiter()
                .GetResult();
        }
        catch (Exception cleanupException)
        {
            _logService.Error(
                "应用程序启动失败后清理已启动资源时发生异常。",
                cleanupException);
        }
        finally
        {
            try
            {
                _startupService?.Dispose();
            }
            catch (Exception disposeException)
            {
                _logService.Error(
                    "应用程序启动失败后释放启动服务时发生异常。",
                    disposeException);
            }

            _startupService = null;

            try
            {
                Shutdown(-1);
            }
            catch (Exception shutdownException)
            {
                _logService.Error(
                    "应用程序启动失败后关闭应用时发生异常。",
                    shutdownException);
                _logService.Dispose();
            }
        }
    }
}

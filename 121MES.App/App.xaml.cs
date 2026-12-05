using System.Windows;
using Mes121.App.Services;
using Mes121.App.Views;

namespace Mes121.App;

public partial class App : Application
{
    private readonly FileLogService _logService = new();
    private AppStartupService? _startupService;
    private int _startupStarted;
    private int _exitStarted;

    protected override void OnStartup(StartupEventArgs e)
    {
        if (Interlocked.Exchange(ref _startupStarted, 1) != 0)
        {
            _logService.Info("重复的应用程序启动请求已忽略。");
            return;
        }

        try
        {
            base.OnStartup(e);
            _logService.Info("应用程序启动开始。");

            _startupService = new AppStartupService(_logService);
            _startupService.Start();
            var mainWindow = new MainWindow(_logService)
            {
                DataContext = _startupService.CreateMainWindowViewModel()
            };

            MainWindow = mainWindow;
            mainWindow.Show();
            _startupService.StartAutoStartPlugins();
            _logService.Info("主窗口已显示，插件自动启动任务已提交。");
        }
        catch (Exception exception)
        {
            HandleStartupFailure(exception);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (Interlocked.Exchange(ref _exitStarted, 1) != 0)
        {
            return;
        }

        try
        {
            _logService.Info("应用程序退出开始。");

            if (_startupService is not null)
            {
                // OnExit is synchronous; StopAsync moves plugin teardown off the
                // UI context and bounds the plugin stop wait with the host
                // shutdown timeout, so this call cannot wait forever.
                _startupService.StopAsync().GetAwaiter().GetResult();
                _logService.Info("应用插件停止等待流程已结束。");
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
                try
                {
                    _logService.Info("应用程序退出清理完成。");
                }
                finally
                {
                    // Dispose 会排空日志队列，确保插件停止和退出异常都已落盘。
                    _logService.Dispose();
                }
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

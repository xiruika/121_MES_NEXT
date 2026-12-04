using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Mes121.App.Services;
using Mes121.App.ViewModels;
using Mes121.App.Views;
using Mes121.Contracts;
using Mes121.Contracts.Logging;
using Xunit;

namespace Mes121.Tests;

public sealed class MainWindowPluginMenuTests
{
    private const string PluginAId = "test.running-a";
    private const string PluginBId = "test.running-b";
    private const string NoViewPluginId = "test.no-view";

    [Fact]
    public void MainWindow_StopsPluginAAndRemovesOnlyItsView()
    {
        RunOnStaThread(() =>
        {
            var context = CreateManager();
            MainWindow? window = null;

            try
            {
                context.Manager.LoadPlugins();

                var pluginA = Assert.IsAssignableFrom<IPlugin>(
                    context.Manager.GetPluginById(PluginAId));
                var pluginB = Assert.IsAssignableFrom<IPlugin>(
                    context.Manager.GetPluginById(PluginBId));

                var startA = context.Manager.StartPluginAsync(PluginAId);
                PumpDispatcherUntil(startA);
                var startB = context.Manager.StartPluginAsync(PluginBId);
                PumpDispatcherUntil(startB);

                var viewModel = new MainWindowViewModel(context.Manager, context.LogService);
                window = new MainWindow
                {
                    DataContext = viewModel
                };
                window.Show();
                window.UpdateLayout();

                var pluginList = Assert.IsType<ListBox>(window.FindName("PluginList"));
                var pluginContent = Assert.IsType<ContentControl>(
                    window.FindName("PluginContent"));

                viewModel.SelectedPlugin = pluginA;
                window.UpdateLayout();
                var viewA = Assert.IsAssignableFrom<FrameworkElement>(pluginContent.Content);

                viewModel.SelectedPlugin = pluginB;
                window.UpdateLayout();
                var viewB = Assert.IsAssignableFrom<FrameworkElement>(pluginContent.Content);
                Assert.NotSame(viewA, viewB);

                viewModel.SelectedPlugin = pluginA;
                window.UpdateLayout();
                Assert.Same(viewA, pluginContent.Content);

                var stopTask = viewModel.StopSelectedPluginCommand.ExecuteAsync(null);
                PumpDispatcherUntil(stopTask);

                Assert.Equal(PluginStatus.Stopped, viewModel.SelectedPluginStatus);
                Assert.Null(viewModel.SelectedPluginError);
                Assert.True(viewModel.CanRemoveSelectedPluginView);
                Assert.Equal(PluginStatus.Stopped, context.Manager.GetPluginStatus(PluginAId));
                Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(PluginBId));
                Assert.False(GetBooleanProperty(pluginA, "WorkerRunning"));
                Assert.True(GetBooleanProperty(pluginB, "WorkerRunning"));

                viewModel.RemoveSelectedPluginViewCommand.Execute(null);
                window.UpdateLayout();

                Assert.IsType<PluginContentPlaceholder>(pluginContent.Content);
                Assert.False(viewModel.CanRemoveSelectedPluginView);

                viewModel.SelectedPlugin = pluginB;
                window.UpdateLayout();
                Assert.Same(viewB, pluginContent.Content);
                Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(PluginBId));
                Assert.True(GetBooleanProperty(pluginB, "WorkerRunning"));

                viewModel.SelectedPlugin = pluginA;
                window.UpdateLayout();
                var stoppedPlaceholder = Assert.IsType<PluginContentPlaceholder>(
                    pluginContent.Content);
                Assert.Contains("已停止", stoppedPlaceholder.Message);
                Assert.True(pluginList.Items.Count >= 2);
            }
            finally
            {
                var stopAllTask = context.Manager.StopAllPluginsAsync();
                PumpDispatcherUntil(stopAllTask);
                window?.Close();
                TryDeleteDirectory(context.TestDirectory);
            }
        });
    }

    [Fact]
    public void PluginWithoutView_ShowsPlaceholderMessage()
    {
        RunOnStaThread(() =>
        {
            var context = CreateManager();

            try
            {
                context.Manager.LoadPlugins();

                var plugin = Assert.IsAssignableFrom<IPlugin>(
                    context.Manager.GetPluginById(NoViewPluginId));
                var viewModel = new MainWindowViewModel(context.Manager, context.LogService)
                {
                    SelectedPlugin = plugin
                };

                var placeholder = Assert.IsType<PluginContentPlaceholder>(
                    viewModel.SelectedPluginContent);

                Assert.Contains("未提供可显示的界面", placeholder.Message);
            }
            finally
            {
                TryDeleteDirectory(context.TestDirectory);
            }
        });
    }

    private static (PluginManager Manager, TestLogService LogService, string TestDirectory)
        CreateManager()
    {
        var testDirectory = Path.Combine(
            Path.GetTempPath(),
            "121MES.Next.MenuTests",
            Guid.NewGuid().ToString("N"));
        var pluginDirectory = Path.Combine(testDirectory, "Plugins");
        Directory.CreateDirectory(pluginDirectory);

        var sourceAssemblyPath = Path.Combine(
            AppContext.BaseDirectory,
            "121MES.TestPlugins.dll");
        var targetAssemblyPath = Path.Combine(
            pluginDirectory,
            "121MES.TestPlugins.dll");
        File.Copy(sourceAssemblyPath, targetAssemblyPath);

        var sourceDepsPath = Path.ChangeExtension(sourceAssemblyPath, ".deps.json");
        if (File.Exists(sourceDepsPath))
        {
            File.Copy(
                sourceDepsPath,
                Path.ChangeExtension(targetAssemblyPath, ".deps.json"));
        }

        var logService = new TestLogService();
        var manager = new PluginManager(logService, pluginDirectory);
        return (manager, logService, testDirectory);
    }

    private static void PumpDispatcherUntil(Task task)
    {
        if (!task.IsCompleted)
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            var frame = new DispatcherFrame();

            _ = task.ContinueWith(
                _ => dispatcher.BeginInvoke(
                    new Action(() => frame.Continue = false)),
                TaskScheduler.Default);

            Dispatcher.PushFrame(frame);
        }

        task.GetAwaiter().GetResult();
    }

    private static bool GetBooleanProperty(IPlugin plugin, string propertyName)
    {
        return (bool)(plugin.GetType()
            .GetProperty(propertyName)?
            .GetValue(plugin)
            ?? throw new InvalidOperationException($"无法读取属性：{propertyName}"));
    }

    private static void RunOnStaThread(Action action)
    {
        Exception? exception = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception caughtException)
            {
                exception = caughtException;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (exception is not null)
        {
            ExceptionDispatchInfo.Capture(exception).Throw();
        }
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
            // 非 Collectible 插件程序集可能仍占用测试 DLL。
        }
        catch (UnauthorizedAccessException)
        {
            // 测试程序退出后可由系统临时目录清理。
        }
    }

    private sealed class TestLogService : ILogService
    {
        public void Info(string message)
        {
        }

        public void Error(string message)
        {
        }

        public void Error(Exception exception)
        {
        }

        public void Error(string message, Exception exception)
        {
        }
    }
}

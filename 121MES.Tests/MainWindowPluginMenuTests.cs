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
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;
using Xunit;

namespace Mes121.Tests;

public sealed class MainWindowPluginMenuTests
{
    private const string PluginAId = "test.running-a";
    private const string PluginBId = "test.running-b";
    private const string NoViewPluginId = "test.no-view";

    [Fact]
    public void MainWindow_ShowsAllPluginViewsAndAllowsRemovedPluginToBeAddedAgain()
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

                Assert.Same(viewModel.PluginContents, pluginContent.Content);
                Assert.Equal(viewModel.PluginItems.Count, viewModel.PluginContents.Count);
                Assert.Equal(
                    viewModel.PluginItems.Count,
                    pluginList.Items.Count);

                viewModel.SelectedPlugin = pluginA;
                var viewAItem = viewModel.PluginContents.Single(
                    item => ReferenceEquals(item.Plugin, pluginA));
                var viewA = Assert.IsAssignableFrom<FrameworkElement>(viewAItem.Content);

                viewModel.SelectedPlugin = pluginB;
                var viewBItem = viewModel.PluginContents.Single(
                    item => ReferenceEquals(item.Plugin, pluginB));
                var viewB = Assert.IsAssignableFrom<FrameworkElement>(viewBItem.Content);
                Assert.NotSame(viewA, viewB);

                viewModel.SelectedPlugin = pluginA;
                var stopTask = viewModel.StopSelectedPluginCommand.ExecuteAsync(null);
                PumpDispatcherUntil(stopTask);

                Assert.Equal(PluginStatus.Stopped, context.Manager.GetPluginStatus(PluginAId));
                Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(PluginBId));
                Assert.False(GetBooleanProperty(pluginA, "WorkerRunning"));
                Assert.True(GetBooleanProperty(pluginB, "WorkerRunning"));
                Assert.True(viewModel.CanRemoveSelectedPluginView);

                var removeTask = viewModel.RemoveSelectedPluginViewCommand.ExecuteAsync(null);
                PumpDispatcherUntil(removeTask);
                window.UpdateLayout();

                Assert.Contains(viewModel.PluginItems, plugin => ReferenceEquals(plugin, pluginA));
                Assert.DoesNotContain(
                    viewModel.PluginContents,
                    item => ReferenceEquals(item.Plugin, pluginA));
                Assert.Null(viewModel.SelectedPlugin);
                Assert.Null(context.Manager.GetPluginById(PluginAId));
                Assert.Null(context.Manager.GetPluginStatus(PluginAId));
                Assert.DoesNotContain(
                    context.Manager.GetAllPlugins(),
                    plugin => plugin.Id == PluginAId);
                Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(PluginBId));
                Assert.True(GetBooleanProperty(pluginB, "WorkerRunning"));

                viewModel.SelectedPlugin = pluginA;
                window.UpdateLayout();

                var readdedItem = viewModel.PluginContents.Single(
                    item => ReferenceEquals(item.Plugin, pluginA));
                Assert.NotSame(viewA, readdedItem.Content);
                Assert.Contains(viewModel.PluginItems, plugin => ReferenceEquals(plugin, pluginA));
                Assert.Same(pluginA, context.Manager.GetPluginById(PluginAId));
                Assert.Equal(PluginStatus.Loaded, context.Manager.GetPluginStatus(PluginAId));
                Assert.Equal(PluginStatus.Loaded, viewModel.SelectedPluginStatus);
                Assert.False(GetBooleanProperty(pluginA, "WorkerRunning"));
                Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(PluginBId));
                Assert.True(GetBooleanProperty(pluginB, "WorkerRunning"));
            }
            finally
            {
                PumpDispatcherUntil(context.Manager.StopAllPluginsAsync());
                window?.Close();
                TryDeleteDirectory(context.TestDirectory);
            }
        });
    }

    [Fact]
    public void PluginWithoutView_AddsPlaceholderToContentCollection()
    {
        RunOnStaThread(() =>
        {
            var context = CreateManager();

            try
            {
                context.Manager.LoadPlugins();

                var plugin = Assert.IsAssignableFrom<IPlugin>(
                    context.Manager.GetPluginById(NoViewPluginId));
                var viewModel = new MainWindowViewModel(context.Manager, context.LogService);
                var contentItem = viewModel.PluginContents.Single(
                    item => ReferenceEquals(item.Plugin, plugin));
                var placeholder = Assert.IsType<PluginContentPlaceholder>(contentItem.Content);

                Assert.Contains("未提供可显示的界面", placeholder.Message);
            }
            finally
            {
                TryDeleteDirectory(context.TestDirectory);
            }
        });
    }

    [Fact]
    public void RemovedPlugin_StaysRemovedAfterRestartUntilReadded()
    {
        RunOnStaThread(() =>
        {
            var context = CreateManager();
            var configService = new TestConfigService();

            try
            {
                context.Manager.LoadPlugins();
                var firstViewModel = new MainWindowViewModel(
                    context.Manager,
                    context.LogService,
                    configService);
                var pluginA = firstViewModel.PluginItems.Single(
                    plugin => plugin.Id == PluginAId);

                firstViewModel.SelectedPlugin = pluginA;
                var removeTask = firstViewModel.RemoveSelectedPluginViewCommand.ExecuteAsync(null);
                PumpDispatcherUntil(removeTask);

                Assert.DoesNotContain(
                    firstViewModel.PluginContents,
                    item => item.Plugin.Id == PluginAId);
                Assert.Contains(PluginAId, configService.DisabledPluginIds);

                var restartedManager = new PluginManager(
                    context.LogService,
                    context.PluginDirectory);
                restartedManager.LoadPlugins();
                var restartedViewModel = new MainWindowViewModel(
                    restartedManager,
                    context.LogService,
                    configService);
                var restartedPluginA = restartedViewModel.PluginItems.Single(
                    plugin => plugin.Id == PluginAId);

                Assert.Contains(
                    restartedViewModel.PluginItems,
                    plugin => plugin.Id == PluginAId);
                Assert.DoesNotContain(
                    restartedViewModel.PluginContents,
                    item => item.Plugin.Id == PluginAId);
                Assert.NotEqual(PluginAId, restartedViewModel.SelectedPlugin?.Id);
                Assert.Null(restartedManager.GetPluginById(PluginAId));
                Assert.Null(restartedManager.GetPluginStatus(PluginAId));

                restartedViewModel.SelectedPlugin = restartedPluginA;

                Assert.Contains(
                    restartedViewModel.PluginContents,
                    item => item.Plugin.Id == PluginAId);
                Assert.Same(
                    restartedPluginA,
                    restartedManager.GetPluginById(PluginAId));
                Assert.Equal(
                    PluginStatus.Loaded,
                    restartedManager.GetPluginStatus(PluginAId));
                Assert.DoesNotContain(PluginAId, configService.DisabledPluginIds);

                PumpDispatcherUntil(context.Manager.StopAllPluginsAsync());
                PumpDispatcherUntil(restartedManager.StopAllPluginsAsync());
            }
            finally
            {
                TryDeleteDirectory(context.TestDirectory);
            }
        });
    }

    private static (
        PluginManager Manager,
        TestLogService LogService,
        string PluginDirectory,
        string TestDirectory)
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
        return (manager, logService, pluginDirectory, testDirectory);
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

    private sealed class TestConfigService : IConfigService
    {
        private readonly Dictionary<string, string> _values = [];

        public IReadOnlyCollection<string> DisabledPluginIds =>
            GetString("Plugins.DisabledIds", string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        public string GetString(string key, string defaultValue)
        {
            return _values.TryGetValue(key, out var value)
                ? value
                : defaultValue;
        }

        public bool SaveString(string key, string value)
        {
            _values[key] = value;
            return true;
        }
    }
}

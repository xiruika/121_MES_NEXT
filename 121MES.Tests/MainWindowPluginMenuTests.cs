using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Mes121.App.Services;
using Mes121.App.Services.Plugins;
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
    private const string HeadlessPluginId = "test.headless";
    private const string StartFailurePluginId = "test.start-failure";
    private const string SlowPluginId = "test.slow";

    [Fact]
    public void MainWindow_WhenViewModelDisposeFails_LogsExceptionAndCompletesClose()
    {
        RunOnStaThread(() =>
        {
            var logService = new RecordingLogService();
            var closed = false;
            var window = new MainWindow(logService)
            {
                DataContext = new ThrowingDisposable()
            };
            window.Closed += (_, _) => closed = true;

            window.Show();
            var exception = Record.Exception(window.Close);

            Assert.Null(exception);
            Assert.True(closed);
            Assert.Contains(
                logService.Errors,
                message => message.Contains(
                        "关闭主窗口时释放主窗口 ViewModel 失败",
                        StringComparison.Ordinal)
                    && message.Contains(
                        "测试窗口释放异常",
                        StringComparison.Ordinal));
        });
    }

    [Fact]
    public void MainWindow_ShowsSelectedPluginViewAndAllowsRemovedPluginToBeAddedAgain()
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

                var autoStartTask = context.Manager.StartAutoStartPluginsAsync();
                PumpDispatcherUntil(autoStartTask);
                var startB = context.Manager.StartPluginAsync(PluginBId);
                PumpDispatcherUntil(startB);

                IPluginService pluginService = context.Manager;
                var viewModel = new MainWindowViewModel(pluginService, context.LogService);
                window = new MainWindow
                {
                    DataContext = viewModel
                };
                window.Show();
                window.UpdateLayout();

                var pluginList = Assert.IsType<ListBox>(window.FindName("PluginList"));
                var pluginContent = Assert.IsType<ContentControl>(
                    window.FindName("PluginContent"));
                var selectedPluginPage = Assert.IsType<Border>(
                    window.FindName("SelectedPluginPage"));
                var emptyPluginState = Assert.IsType<Border>(
                    window.FindName("EmptyPluginState"));
                var startButton = Assert.IsType<Button>(
                    window.FindName("StartSelectedPluginButton"));

                Assert.Single(viewModel.PluginContent.PluginContents);
                Assert.NotNull(viewModel.PluginContent.SelectedContent);
                Assert.Same(
                    viewModel.PluginContent.SelectedContent?.Content,
                    pluginContent.Content);
                Assert.Equal(Visibility.Visible, selectedPluginPage.Visibility);
                Assert.Equal(Visibility.Collapsed, emptyPluginState.Visibility);
                Assert.Equal(
                    viewModel.PluginMenu.PluginItems.Count,
                    pluginList.Items.Count);

                SelectPlugin(viewModel.PluginMenu, pluginA);
                var viewAItem = viewModel.PluginContent.PluginContents.Single(
                    item => ReferenceEquals(item.Plugin, pluginA));
                var viewA = Assert.IsAssignableFrom<FrameworkElement>(viewAItem.Content);
                Assert.Same(viewAItem, viewModel.PluginContent.SelectedContent);
                window.UpdateLayout();
                Assert.Same(viewA, pluginContent.Content);
                Assert.Same(
                    viewModel.PluginMenu.StartSelectedPluginCommand,
                    startButton.Command);
                Assert.False(startButton.IsEnabled);
                Assert.Equal(Visibility.Visible, selectedPluginPage.Visibility);
                Assert.Equal(Visibility.Collapsed, emptyPluginState.Visibility);

                SelectPlugin(viewModel.PluginMenu, pluginB);
                var viewBItem = viewModel.PluginContent.PluginContents.Single(
                    item => ReferenceEquals(item.Plugin, pluginB));
                var viewB = Assert.IsAssignableFrom<FrameworkElement>(viewBItem.Content);
                Assert.NotSame(viewA, viewB);
                Assert.Same(viewBItem, viewModel.PluginContent.SelectedContent);
                window.UpdateLayout();
                Assert.Same(viewB, pluginContent.Content);

                SelectPlugin(viewModel.PluginMenu, pluginA);
                Assert.Same(viewAItem, viewModel.PluginContent.SelectedContent);
                window.UpdateLayout();
                Assert.Same(viewA, pluginContent.Content);
                Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(PluginAId));
                Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(PluginBId));
                Assert.True(GetBooleanProperty(pluginA, "WorkerRunning"));
                Assert.True(GetBooleanProperty(pluginB, "WorkerRunning"));

                var stopTask = viewModel.PluginMenu.StopSelectedPluginCommand.ExecuteAsync(null);
                PumpDispatcherUntil(stopTask);

                Assert.Equal(PluginStatus.Stopped, context.Manager.GetPluginStatus(PluginAId));
                Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(PluginBId));
                Assert.False(GetBooleanProperty(pluginA, "WorkerRunning"));
                Assert.True(GetBooleanProperty(pluginB, "WorkerRunning"));
                window.UpdateLayout();
                Assert.True(startButton.IsEnabled);
                Assert.True(viewModel.RemoveSelectedPluginViewCommand.CanExecute(null));

                var removeTask = viewModel.RemoveSelectedPluginViewCommand.ExecuteAsync(null);
                PumpDispatcherUntil(removeTask);
                window.UpdateLayout();

                Assert.Contains(
                    viewModel.PluginMenu.PluginItems,
                    item => ReferenceEquals(item.Plugin, pluginA));
                Assert.DoesNotContain(
                    viewModel.PluginContent.PluginContents,
                    item => ReferenceEquals(item.Plugin, pluginA));
                Assert.Null(viewModel.PluginMenu.SelectedMenuItem);
                Assert.Null(viewModel.PluginContent.SelectedContent);
                Assert.False(viewModel.PluginContent.Contains(pluginA));
                Assert.Null(pluginContent.Content);
                Assert.Equal(Visibility.Collapsed, selectedPluginPage.Visibility);
                Assert.Equal(Visibility.Visible, emptyPluginState.Visibility);
                Assert.Null(context.Manager.GetPluginById(PluginAId));
                Assert.Null(context.Manager.GetPluginStatus(PluginAId));
                Assert.DoesNotContain(
                    context.Manager.GetAllPlugins(),
                    plugin => plugin.Id == PluginAId);
                Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(PluginBId));
                Assert.True(GetBooleanProperty(pluginB, "WorkerRunning"));

                SelectPlugin(viewModel.PluginMenu, pluginA);
                window.UpdateLayout();

                var readdedItem = viewModel.PluginContent.PluginContents.Single(
                    item => ReferenceEquals(item.Plugin, pluginA));
                Assert.NotSame(viewA, readdedItem.Content);
                Assert.Contains(
                    viewModel.PluginMenu.PluginItems,
                    item => ReferenceEquals(item.Plugin, pluginA));
                Assert.Same(pluginA, context.Manager.GetPluginById(PluginAId));
                Assert.Equal(PluginStatus.Loaded, context.Manager.GetPluginStatus(PluginAId));
                Assert.Equal(PluginStatus.Loaded, viewModel.PluginMenu.SelectedMenuItem?.Status);
                Assert.Same(readdedItem, viewModel.PluginContent.SelectedContent);
                Assert.Same(readdedItem.Content, pluginContent.Content);
                Assert.Equal(Visibility.Visible, selectedPluginPage.Visibility);
                Assert.Equal(Visibility.Collapsed, emptyPluginState.Visibility);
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
    public void PluginWithDefaultCreateView_AddsFallbackContent()
    {
        RunOnStaThread(() =>
        {
            var context = CreateManager();

            try
            {
                context.Manager.LoadPlugins();

                var plugin = Assert.IsAssignableFrom<IPlugin>(
                    context.Manager.GetPluginById(HeadlessPluginId));
                IPluginService pluginService = context.Manager;
                var viewModel = new MainWindowViewModel(pluginService, context.LogService);
                try
                {
                    SelectPlugin(viewModel.PluginMenu, plugin);
                    var contentItem = viewModel.PluginContent.PluginContents.Single(
                        item => ReferenceEquals(item.Plugin, plugin));
                    var fallback = Assert.IsType<Border>(contentItem.Content);
                    var panel = Assert.IsType<StackPanel>(fallback.Child);
                    var message = panel.Children
                        .OfType<TextBlock>()
                        .Last()
                        .Text;

                    Assert.Contains("未提供可显示的界面", message);
                    Assert.Same(contentItem, viewModel.PluginContent.SelectedContent);
                }
                finally
                {
                    viewModel.Dispose();
                }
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
                IPluginService firstPluginService = context.Manager;
                var firstViewModel = new MainWindowViewModel(
                    firstPluginService,
                    context.LogService,
                    configService);
                var pluginA = firstViewModel.PluginMenu.PluginItems
                    .Single(plugin => plugin.Id == PluginAId)
                    .Plugin;

                SelectPlugin(firstViewModel.PluginMenu, pluginA);
                var removeTask = firstViewModel.RemoveSelectedPluginViewCommand.ExecuteAsync(null);
                PumpDispatcherUntil(removeTask);

                Assert.DoesNotContain(
                    firstViewModel.PluginContent.PluginContents,
                    item => item.Plugin.Id == PluginAId);
                Assert.Contains(PluginAId, configService.DisabledPluginIds);

                var restartedManager = new PluginManager(
                    context.LogService,
                    context.PluginDirectory);
                restartedManager.LoadPlugins();
                IPluginService restartedPluginService = restartedManager;
                var restartedViewModel = new MainWindowViewModel(
                    restartedPluginService,
                    context.LogService,
                    configService);
                var restartedPluginItem = restartedViewModel.PluginMenu.PluginItems.Single(
                    plugin => plugin.Id == PluginAId);

                Assert.Contains(
                    restartedViewModel.PluginMenu.PluginItems,
                    plugin => plugin.Id == PluginAId);
                Assert.DoesNotContain(
                    restartedViewModel.PluginContent.PluginContents,
                    item => item.Plugin.Id == PluginAId);
                Assert.NotEqual(PluginAId, restartedViewModel.PluginMenu.SelectedMenuItem?.Plugin.Id);
                Assert.Null(restartedManager.GetPluginById(PluginAId));
                Assert.Null(restartedManager.GetPluginStatus(PluginAId));

                restartedViewModel.PluginMenu.SelectedMenuItem = restartedPluginItem;

                Assert.Contains(
                    restartedViewModel.PluginContent.PluginContents,
                    item => item.Plugin.Id == PluginAId);
                Assert.Same(
                    restartedPluginItem.Plugin,
                    restartedManager.GetPluginById(PluginAId));
                Assert.Equal(
                    PluginStatus.Loaded,
                    restartedManager.GetPluginStatus(PluginAId));
                Assert.DoesNotContain(PluginAId, configService.DisabledPluginIds);

                PumpDispatcherUntil(context.Manager.StopAllPluginsAsync());
                PumpDispatcherUntil(restartedManager.StopAllPluginsAsync());
                firstViewModel.Dispose();
                restartedViewModel.Dispose();
            }
            finally
            {
                TryDeleteDirectory(context.TestDirectory);
            }
        });
    }

    [Fact]
    public void PluginStatusChanged_UpdatesMenuOnDispatcherAndStopsAfterDispose()
    {
        RunOnStaThread(() =>
        {
            var context = CreateManager();
            MainWindowViewModel? viewModel = null;

            try
            {
                context.Manager.LoadPlugins();
                IPluginService pluginService = context.Manager;
                viewModel = new MainWindowViewModel(pluginService, context.LogService);

                var pluginAItem = viewModel.PluginMenu.PluginItems.Single(
                    item => item.Id == PluginAId);
                var failureItem = viewModel.PluginMenu.PluginItems.Single(
                    item => item.Id == "test.start-failure");
                var stopFailureItem = viewModel.PluginMenu.PluginItems.Single(
                    item => item.Id == "test.stop-failure");
                var backgroundFailureItem = viewModel.PluginMenu.PluginItems.Single(
                    item => item.Id == "test.background-failure");
                viewModel.PluginMenu.SelectedMenuItem = pluginAItem;

                Assert.Equal(PluginStatus.Loaded, pluginAItem.Status);

                var startTask = Task.Run(() => context.Manager.StartPluginAsync(PluginAId));
                PumpDispatcherUntil(startTask);

                Assert.Equal(PluginStatus.Running, pluginAItem.Status);
                Assert.Equal("运行中", pluginAItem.StatusText);
                Assert.Equal(PluginStatus.Running, viewModel.PluginMenu.SelectedMenuItem?.Status);

                // 从其他入口在后台线程停止插件，菜单和选中状态仍应通过 Dispatcher 更新。
                var stopTask = Task.Run(() => context.Manager.StopPluginAsync(PluginAId));
                PumpDispatcherUntil(stopTask);

                Assert.Equal(PluginStatus.Stopped, pluginAItem.Status);
                Assert.Equal(PluginStatus.Stopped, viewModel.PluginMenu.SelectedMenuItem?.Status);

                var failureTask = Task.Run(
                    () => context.Manager.StartPluginAsync("test.start-failure"));
                PumpDispatcherUntil(failureTask);

                Assert.Equal(PluginStatus.Faulted, failureItem.Status);
                Assert.Contains(
                    "测试启动失败",
                    failureItem.ErrorMessage,
                    StringComparison.Ordinal);

                var startStopFailureTask = Task.Run(
                    () => context.Manager.StartPluginAsync("test.stop-failure"));
                PumpDispatcherUntil(startStopFailureTask);

                Assert.Equal(PluginStatus.Running, stopFailureItem.Status);

                var stopFailureTask = Task.Run(
                    () => context.Manager.StopPluginAsync("test.stop-failure"));
                PumpDispatcherUntil(stopFailureTask);

                Assert.Equal(PluginStatus.Faulted, stopFailureItem.Status);
                Assert.Contains(
                    "测试停止失败",
                    stopFailureItem.ErrorMessage,
                    StringComparison.Ordinal);

                var startBackgroundFailureTask = Task.Run(
                    () => context.Manager.StartPluginAsync("test.background-failure"));
                PumpDispatcherUntil(startBackgroundFailureTask);

                Assert.Equal(PluginStatus.Running, backgroundFailureItem.Status);

                var backgroundFailureStopTask = Task.Run(
                    () => context.Manager.StopPluginAsync("test.background-failure"));
                PumpDispatcherUntil(backgroundFailureStopTask);

                Assert.Equal(PluginStatus.Faulted, backgroundFailureItem.Status);
                Assert.Contains(
                    "测试后台任务异常",
                    backgroundFailureItem.ErrorMessage,
                    StringComparison.Ordinal);

                var statusAtDispose = pluginAItem.Status;
                viewModel.Dispose();
                viewModel.Dispose();

                var restartTask = Task.Run(() => context.Manager.StartPluginAsync(PluginAId));
                PumpDispatcherUntil(restartTask);

                Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(PluginAId));
                Assert.Equal(statusAtDispose, pluginAItem.Status);
            }
            finally
            {
                viewModel?.Dispose();
                PumpDispatcherUntil(context.Manager.StopAllPluginsAsync());
                TryDeleteDirectory(context.TestDirectory);
            }
        });
    }

    [Fact]
    public void StartSelectedPluginCommand_StartsLoadedPlugin_AndDisablesStartWhileRunning()
    {
        RunOnStaThread(() =>
        {
            var context = CreateManager();
            MainWindowViewModel? viewModel = null;

            try
            {
                context.Manager.LoadPlugins();
                IPluginService pluginService = context.Manager;
                viewModel = new MainWindowViewModel(
                    pluginService,
                    context.LogService);
                var plugin = viewModel.PluginMenu.PluginItems
                    .Single(item => item.Id == PluginBId)
                    .Plugin;

                Assert.False(plugin.AutoStart);
                SelectPlugin(viewModel.PluginMenu, plugin);

                Assert.Equal(
                    PluginStatus.Loaded,
                    viewModel.PluginMenu.SelectedMenuItem?.Status);
                Assert.True(viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));
                Assert.True(
                    viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));

                var startTask =
                    viewModel.PluginMenu.StartSelectedPluginCommand
                        .ExecuteAsync(null);
                PumpDispatcherUntil(startTask);

                Assert.Equal(
                    PluginStatus.Running,
                    pluginService.GetPluginStatus(PluginBId));
                Assert.Equal(
                    PluginStatus.Running,
                    viewModel.PluginMenu.SelectedMenuItem?.Status);
                Assert.False(viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));
                Assert.False(
                    viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));
                Assert.True(viewModel.PluginMenu.StopSelectedPluginCommand.CanExecute(null));
                Assert.Equal(1, GetIntProperty(plugin, "StartCount"));
                Assert.True(GetBooleanProperty(plugin, "WorkerRunning"));
            }
            finally
            {
                viewModel?.Dispose();
                PumpDispatcherUntil(context.Manager.StopAllPluginsAsync());
                TryDeleteDirectory(context.TestDirectory);
            }
        });
    }

    [Fact]
    public void StartSelectedPluginCommand_RestartsStoppedPlugin()
    {
        RunOnStaThread(() =>
        {
            var context = CreateManager();
            MainWindowViewModel? viewModel = null;

            try
            {
                context.Manager.LoadPlugins();
                IPluginService pluginService = context.Manager;
                viewModel = new MainWindowViewModel(
                    pluginService,
                    context.LogService);
                var plugin = viewModel.PluginMenu.PluginItems
                    .Single(item => item.Id == PluginBId)
                    .Plugin;
                SelectPlugin(viewModel.PluginMenu, plugin);

                PumpDispatcherUntil(
                    viewModel.PluginMenu.StartSelectedPluginCommand
                        .ExecuteAsync(null));
                PumpDispatcherUntil(
                    viewModel.PluginMenu.StopSelectedPluginCommand
                        .ExecuteAsync(null));

                Assert.Equal(
                    PluginStatus.Stopped,
                    pluginService.GetPluginStatus(PluginBId));
                Assert.True(viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));

                PumpDispatcherUntil(
                    viewModel.PluginMenu.StartSelectedPluginCommand
                        .ExecuteAsync(null));

                Assert.Equal(
                    PluginStatus.Running,
                    pluginService.GetPluginStatus(PluginBId));
                Assert.Equal(2, GetIntProperty(plugin, "StartCount"));
                Assert.Equal(1, GetIntProperty(plugin, "StopCount"));
                Assert.True(viewModel.PluginMenu.StopSelectedPluginCommand.CanExecute(null));
                Assert.False(viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));
            }
            finally
            {
                viewModel?.Dispose();
                PumpDispatcherUntil(context.Manager.StopAllPluginsAsync());
                TryDeleteDirectory(context.TestDirectory);
            }
        });
    }

    [Fact]
    public void StartSelectedPluginCommand_FaultedPluginCanRetryAndShowsError()
    {
        RunOnStaThread(() =>
        {
            var context = CreateManager();
            MainWindowViewModel? viewModel = null;

            try
            {
                context.Manager.LoadPlugins();
                IPluginService pluginService = context.Manager;
                viewModel = new MainWindowViewModel(
                    pluginService,
                    context.LogService);
                var plugin = viewModel.PluginMenu.PluginItems
                    .Single(item => item.Id == StartFailurePluginId)
                    .Plugin;
                SelectPlugin(viewModel.PluginMenu, plugin);

                Assert.Equal(
                    PluginStatus.Loaded,
                    viewModel.PluginMenu.SelectedMenuItem?.Status);
                Assert.True(viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));

                PumpDispatcherUntil(
                    viewModel.PluginMenu.StartSelectedPluginCommand
                        .ExecuteAsync(null));

                Assert.Equal(
                    PluginStatus.Faulted,
                    pluginService.GetPluginStatus(StartFailurePluginId));
                Assert.True(viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));
                Assert.True(
                    viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));
                Assert.Contains(
                    "测试启动失败",
                    viewModel.PluginMenu.SelectedMenuItem?.ErrorMessageSummary,
                    StringComparison.Ordinal);
                Assert.Equal(1, GetIntProperty(plugin, "StartCount"));

                // Faulted 状态应允许再次尝试启动。
                PumpDispatcherUntil(
                    viewModel.PluginMenu.StartSelectedPluginCommand
                        .ExecuteAsync(null));

                Assert.Equal(
                    PluginStatus.Faulted,
                    pluginService.GetPluginStatus(StartFailurePluginId));
                Assert.Equal(2, GetIntProperty(plugin, "StartCount"));
                Assert.True(viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));
                Assert.Contains(
                    "测试启动失败",
                    viewModel.PluginMenu.SelectedMenuItem?.ErrorMessageSummary,
                    StringComparison.Ordinal);
            }
            finally
            {
                viewModel?.Dispose();
                PumpDispatcherUntil(context.Manager.StopAllPluginsAsync());
                TryDeleteDirectory(context.TestDirectory);
            }
        });
    }

    [Fact]
    public void StartSelectedPluginCommand_IsDisabledWhilePluginIsStarting()
    {
        RunOnStaThread(() =>
        {
            var context = CreateManager();
            MainWindowViewModel? viewModel = null;

            try
            {
                context.Manager.LoadPlugins();
                IPluginService pluginService = context.Manager;
                viewModel = new MainWindowViewModel(
                    pluginService,
                    context.LogService);
                var plugin = viewModel.PluginMenu.PluginItems
                    .Single(item => item.Id == SlowPluginId)
                    .Plugin;
                SelectPlugin(viewModel.PluginMenu, plugin);

                var startTask =
                    viewModel.PluginMenu.StartSelectedPluginCommand
                        .ExecuteAsync(null);

                Assert.Equal(
                    PluginStatus.Starting,
                    viewModel.PluginMenu.SelectedMenuItem?.Status);
                Assert.False(viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));
                Assert.False(
                    viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));
                Assert.False(viewModel.PluginMenu.StopSelectedPluginCommand.CanExecute(null));
                Assert.False(
                    viewModel.PluginMenu.StopSelectedPluginCommand.CanExecute(null));

                PumpDispatcherUntil(startTask);

                Assert.Equal(
                    PluginStatus.Running,
                    pluginService.GetPluginStatus(SlowPluginId));
                Assert.Equal(
                    PluginStatus.Running,
                    viewModel.PluginMenu.SelectedMenuItem?.Status);
                Assert.True(viewModel.PluginMenu.StopSelectedPluginCommand.CanExecute(null));
                Assert.False(viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));
            }
            finally
            {
                viewModel?.Dispose();
                PumpDispatcherUntil(context.Manager.StopAllPluginsAsync());
                TryDeleteDirectory(context.TestDirectory);
            }
        });
    }

    [Fact]
    public void StopSelectedPluginCommand_IsDisabledWhileStopping_ThenStartWorksAgain()
    {
        RunOnStaThread(() =>
        {
            var context = CreateManager();
            MainWindowViewModel? viewModel = null;

            try
            {
                context.Manager.LoadPlugins();
                IPluginService pluginService = context.Manager;
                viewModel = new MainWindowViewModel(
                    pluginService,
                    context.LogService);
                var plugin = viewModel.PluginMenu.PluginItems
                    .Single(item => item.Id == SlowPluginId)
                    .Plugin;
                SelectPlugin(viewModel.PluginMenu, plugin);

                PumpDispatcherUntil(
                    viewModel.PluginMenu.StartSelectedPluginCommand
                        .ExecuteAsync(null));
                Assert.Equal(
                    PluginStatus.Running,
                    pluginService.GetPluginStatus(SlowPluginId));

                var stopTask =
                    viewModel.PluginMenu.StopSelectedPluginCommand
                        .ExecuteAsync(null);

                Assert.Equal(
                    PluginStatus.Stopping,
                    viewModel.PluginMenu.SelectedMenuItem?.Status);
                Assert.False(viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));
                Assert.False(viewModel.PluginMenu.StopSelectedPluginCommand.CanExecute(null));
                Assert.False(
                    viewModel.PluginMenu.StopSelectedPluginCommand.CanExecute(null));

                PumpDispatcherUntil(stopTask);

                Assert.Equal(
                    PluginStatus.Stopped,
                    pluginService.GetPluginStatus(SlowPluginId));
                Assert.True(viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));
                Assert.False(viewModel.PluginMenu.StopSelectedPluginCommand.CanExecute(null));

                PumpDispatcherUntil(
                    viewModel.PluginMenu.StartSelectedPluginCommand
                        .ExecuteAsync(null));

                Assert.Equal(
                    PluginStatus.Running,
                    pluginService.GetPluginStatus(SlowPluginId));
                Assert.Equal(2, GetIntProperty(plugin, "StartCount"));
                Assert.Equal(1, GetIntProperty(plugin, "StopCount"));
            }
            finally
            {
                viewModel?.Dispose();
                PumpDispatcherUntil(context.Manager.StopAllPluginsAsync());
                TryDeleteDirectory(context.TestDirectory);
            }
        });
    }

    [Fact]
    public void RemovedPluginView_WhenReselected_CanBeStarted()
    {
        RunOnStaThread(() =>
        {
            var context = CreateManager();
            MainWindowViewModel? viewModel = null;

            try
            {
                context.Manager.LoadPlugins();
                IPluginService pluginService = context.Manager;
                viewModel = new MainWindowViewModel(
                    pluginService,
                    context.LogService);
                var plugin = viewModel.PluginMenu.PluginItems
                    .Single(item => item.Id == PluginBId)
                    .Plugin;
                SelectPlugin(viewModel.PluginMenu, plugin);

                Assert.True(viewModel.RemoveSelectedPluginViewCommand.CanExecute(null));
                PumpDispatcherUntil(
                    viewModel.RemoveSelectedPluginViewCommand
                        .ExecuteAsync(null));

                Assert.Null(pluginService.GetPluginById(PluginBId));
                Assert.Null(viewModel.PluginMenu.SelectedMenuItem);
                Assert.False(viewModel.PluginContent.Contains(plugin));

                // 重新选择菜单项时应自动重新注册插件并恢复界面。
                SelectPlugin(viewModel.PluginMenu, plugin);

                Assert.Same(plugin, pluginService.GetPluginById(PluginBId));
                Assert.Equal(
                    PluginStatus.Loaded,
                    viewModel.PluginMenu.SelectedMenuItem?.Status);
                Assert.True(viewModel.PluginMenu.StartSelectedPluginCommand.CanExecute(null));
                Assert.True(viewModel.PluginContent.Contains(plugin));

                PumpDispatcherUntil(
                    viewModel.PluginMenu.StartSelectedPluginCommand
                        .ExecuteAsync(null));

                Assert.Equal(
                    PluginStatus.Running,
                    pluginService.GetPluginStatus(PluginBId));
            }
            finally
            {
                viewModel?.Dispose();
                PumpDispatcherUntil(context.Manager.StopAllPluginsAsync());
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
        var pluginPackageDirectory = Path.Combine(
            pluginDirectory,
            "121MES.TestPlugins");
        Directory.CreateDirectory(pluginPackageDirectory);

        var sourceAssemblyPath = Path.Combine(
            AppContext.BaseDirectory,
            "121MES.TestPlugins.dll");
        var targetAssemblyPath = Path.Combine(
            pluginPackageDirectory,
            "121MES.TestPlugins.dll");
        File.Copy(sourceAssemblyPath, targetAssemblyPath);

        var sourceDepsPath = Path.ChangeExtension(sourceAssemblyPath, ".deps.json");
        if (File.Exists(sourceDepsPath))
        {
            File.Copy(
                sourceDepsPath,
                Path.ChangeExtension(targetAssemblyPath, ".deps.json"));
        }

        File.WriteAllText(
            Path.Combine(pluginPackageDirectory, "plugin.json"),
            """
            {
              "entryAssembly": "121MES.TestPlugins.dll"
            }
            """);

        var logService = new TestLogService();
        var manager = new PluginManager(logService, pluginDirectory);
        return (manager, logService, pluginDirectory, testDirectory);
    }

    private static void SelectPlugin(
        PluginMenuViewModel pluginMenu,
        IPlugin plugin)
    {
        pluginMenu.SelectedMenuItem = pluginMenu.PluginItems.Single(
            item => ReferenceEquals(item.Plugin, plugin));
    }

    private static void PumpDispatcherUntil(Task task)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;

        if (!task.IsCompleted)
        {
            var frame = new DispatcherFrame();

            _ = task.ContinueWith(
                _ => dispatcher.BeginInvoke(
                    new Action(() => frame.Continue = false)),
                TaskScheduler.Default);

            Dispatcher.PushFrame(frame);
        }

        task.GetAwaiter().GetResult();
        dispatcher.Invoke(
            new Action(() => { }),
            DispatcherPriority.ApplicationIdle);
    }

    private static bool GetBooleanProperty(IPlugin plugin, string propertyName)
    {
        return (bool)(plugin.GetType()
            .GetProperty(propertyName)?
            .GetValue(plugin)
            ?? throw new InvalidOperationException($"无法读取属性：{propertyName}"));
    }

    private static int GetIntProperty(IPlugin plugin, string propertyName)
    {
        return (int)(plugin.GetType()
            .GetProperty(propertyName)?
            .GetValue(plugin)
            ?? throw new InvalidOperationException($"无法读取属性：{propertyName}"));
    }

    private static void RunOnStaThread(Action action)
    {
        Exception? exception = null;
        var thread = new Thread(() =>
        {
            // 与真实 WPF 应用一致，让 AsyncRelayCommand 的续延回到 Dispatcher，
            // 避免命令完成后在线程池线程刷新按钮状态导致跨线程访问。
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherSynchronizationContext(
                    Dispatcher.CurrentDispatcher));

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

    private sealed class RecordingLogService : ILogService
    {
        public List<string> Errors { get; } = [];

        public void Info(string message)
        {
        }

        public void Error(string message)
        {
            Errors.Add(message);
        }

        public void Error(Exception exception)
        {
            Errors.Add(exception.Message);
        }

        public void Error(string message, Exception exception)
        {
            Errors.Add($"{message} {exception.Message}");
        }
    }

    private sealed class ThrowingDisposable : IDisposable
    {
        public void Dispose()
        {
            throw new InvalidOperationException("测试窗口释放异常。");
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

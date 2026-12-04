using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Threading;
using Mes121.App.Services;
using Mes121.Contracts;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;
using Mes121.SamplePlugin.ViewModels;
using Mes121.SamplePlugin.Views;
using Xunit;

namespace Mes121.Tests;

[Collection("Plugin assembly load tests")]
public sealed class SamplePluginTests
{
    [Fact]
    public void SamplePlugin_ProvidesMetadataAndView()
    {
        RunOnStaThread(() =>
        {
            var plugin = new Mes121.SamplePlugin.ExamplePlugin();

            Assert.Equal("sample.plugin", plugin.Id);
            Assert.Equal("示例插件", plugin.Name);
            Assert.True(plugin.AutoStart);
            AssertViewUsesViewModel(plugin, "示例插件");
        });
    }

    [Fact]
    public async Task SamplePlugin_CommandUpdatesFeedbackAndLifecycleIsIdempotent()
    {
        await RunOnStaThreadAsync(async () =>
        {
            var plugin = new Mes121.SamplePlugin.ExamplePlugin();
            var logService = new TestLogService();
            var configService = new TestConfigService();
            var pluginContext = new PluginContext(logService, configService);
            plugin.Initialize(pluginContext);
            var view = Assert.IsType<SamplePluginView>(plugin.CreateView());
            var viewModel = Assert.IsType<SamplePluginViewModel>(view.DataContext);

            viewModel.PerformSampleActionCommand.Execute(null);
            Assert.Contains("RelayCommand", viewModel.Feedback);

            await plugin.StartAsync(CancellationToken.None);
            await plugin.StartAsync(CancellationToken.None);
            await WaitUntilAsync(
                () => viewModel.Status.Contains(
                    "后台任务正在运行",
                    StringComparison.Ordinal),
                "插件启动后未更新运行状态。");
            Assert.Single(
                logService.InfoMessages,
                message => message.Contains(
                    "示例插件 已启动后台任务",
                    StringComparison.Ordinal));
            pluginContext.SaveConfig("SamplePlugin.TestValue", "available");
            Assert.Equal(
                "available",
                pluginContext.GetConfig("SamplePlugin.TestValue"));

            await Task.Delay(TimeSpan.FromMilliseconds(1100));
            Assert.Contains("已运行", viewModel.Status, StringComparison.Ordinal);

            await plugin.StopAsync();
            await WaitUntilAsync(
                () => string.Equals(
                    viewModel.Status,
                    "插件已停止。",
                    StringComparison.Ordinal),
                "插件停止后未更新停止状态。");

            await plugin.StopAsync();
            Assert.Equal("插件已停止。", viewModel.Status);

            await Task.Delay(TimeSpan.FromMilliseconds(1100));
            Assert.Equal("插件已停止。", viewModel.Status);
        });
    }

    [Fact]
    public async Task SamplePlugin_RapidStartStopLeavesNoBackgroundUpdates()
    {
        await RunOnStaThreadAsync(async () =>
        {
            var plugin = new Mes121.SamplePlugin.ExamplePlugin();
            var view = Assert.IsType<SamplePluginView>(plugin.CreateView());
            var viewModel = Assert.IsType<SamplePluginViewModel>(view.DataContext);

            for (var iteration = 0; iteration < 3; iteration++)
            {
                await plugin.StartAsync(CancellationToken.None);
                await plugin.StopAsync();
            }

            await plugin.StopAsync();
            await WaitUntilAsync(
                () => string.Equals(
                    viewModel.Status,
                    "插件已停止。",
                    StringComparison.Ordinal),
                "快速启停后未进入停止状态。");

            await Task.Delay(TimeSpan.FromMilliseconds(1100));
            Assert.Equal("插件已停止。", viewModel.Status);
        });
    }

    [Fact]
    public async Task SamplePluginViewModel_BackgroundUpdatesUseDispatcher()
    {
        await RunOnStaThreadAsync(async () =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            var uiThreadId = Environment.CurrentManagedThreadId;
            var statusUpdateThreadIds = new List<int>();
            var viewModel = new SamplePluginViewModel(
                "测试插件",
                "验证后台线程更新",
                dispatcher);
            viewModel.PropertyChanged += (_, eventArgs) =>
            {
                if (string.Equals(
                    eventArgs.PropertyName,
                    nameof(SamplePluginViewModel.Status),
                    StringComparison.Ordinal))
                {
                    statusUpdateThreadIds.Add(
                        Environment.CurrentManagedThreadId);
                }
            };

            await Task.Run(viewModel.MarkRunning);
            await WaitUntilAsync(
                () => viewModel.Status.Contains(
                    "后台任务正在运行",
                    StringComparison.Ordinal),
                "后台运行状态未更新。");

            await Task.Run(viewModel.MarkStopped);
            viewModel.MarkRunning();
            await WaitUntilAsync(
                () => viewModel.Status.Contains(
                    "后台任务正在运行",
                    StringComparison.Ordinal),
                "快速重启后未恢复运行状态。");
            await Task.Delay(100);
            Assert.Contains(
                "后台任务正在运行",
                viewModel.Status,
                StringComparison.Ordinal);

            await Task.Run(
                () =>
                {
                    viewModel.MarkRunning();
                    viewModel.MarkStopped();
                    viewModel.UpdateRuntime(TimeSpan.FromSeconds(99));
                });
            await WaitUntilAsync(
                () => string.Equals(
                    viewModel.Status,
                    "插件已停止。",
                    StringComparison.Ordinal),
                "停止状态未更新。");
            await Task.Delay(100);

            Assert.NotEmpty(statusUpdateThreadIds);
            Assert.All(
                statusUpdateThreadIds,
                threadId => Assert.Equal(uiThreadId, threadId));
            Assert.Equal("插件已停止。", viewModel.Status);
        });
    }

    private static void AssertViewUsesViewModel(
        IPlugin plugin,
        string expectedTitle)
    {
        var view = Assert.IsType<SamplePluginView>(plugin.CreateView());
        var viewModel = Assert.IsType<SamplePluginViewModel>(view.DataContext);

        Assert.Equal(expectedTitle, viewModel.Title);
        Assert.False(string.IsNullOrWhiteSpace(viewModel.Description));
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

    private static Task RunOnStaThreadAsync(Func<Task> action)
    {
        var completion = new TaskCompletionSource<object?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherSynchronizationContext(dispatcher));

            Task actionTask;
            try
            {
                actionTask = action();
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
                ShutdownDispatcher(dispatcher);
                return;
            }

            actionTask.ContinueWith(
                completedTask =>
                {
                    if (completedTask.IsCanceled)
                    {
                        completion.TrySetCanceled();
                    }
                    else if (completedTask.IsFaulted)
                    {
                        completion.TrySetException(
                            completedTask.Exception!.InnerExceptions);
                    }
                    else
                    {
                        completion.TrySetResult(null);
                    }

                    ShutdownDispatcher(dispatcher);
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);

            Dispatcher.Run();
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        try
        {
            completion.Task.GetAwaiter().GetResult();
        }
        finally
        {
            thread.Join();
        }

        return Task.CompletedTask;
    }

    private static async Task WaitUntilAsync(
        Func<bool> condition,
        string failureMessage)
    {
        var timeout = DateTime.UtcNow.AddSeconds(5);

        while (!condition())
        {
            if (DateTime.UtcNow >= timeout)
            {
                Assert.Fail(failureMessage);
            }

            await Task.Delay(10);
        }
    }

    private static void ShutdownDispatcher(Dispatcher dispatcher)
    {
        try
        {
            dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
        }
        catch (InvalidOperationException)
        {
            // Dispatcher 已进入关闭流程。
        }
    }

    private sealed class TestLogService : ILogService
    {
        private readonly List<string> _infoMessages = [];

        public IReadOnlyList<string> InfoMessages => _infoMessages;

        public void Info(string message)
        {
            _infoMessages.Add(message);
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
        private readonly Dictionary<string, string> _values =
            new(StringComparer.Ordinal);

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

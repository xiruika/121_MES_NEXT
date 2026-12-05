using System.Diagnostics;
using System.IO;
using System.Reflection;
using Mes121.App.Services;
using Mes121.App.Services.Plugins;
using Mes121.Contracts;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;
using Xunit;

namespace Mes121.Tests;

public sealed class AppStartupServiceTests
{
    private const string StartupCancellationPluginId = "test.startup-cancellation";
    private const string StopFailurePluginId = "test.stop-failure";

    [Fact]
    public async Task Start_WhenStartupFactoryFails_ResetsStateAndAllowsRetry()
    {
        var startAttempts = 0;
        var context = CreateContext(
            (logService, configService, pluginDirectory) =>
            {
                return new AppStartupService(
                    logService,
                    pluginDirectory,
                    configService,
                    (pluginContext, resolvedConfigService) =>
                    {
                        startAttempts++;
                        if (startAttempts == 1)
                        {
                            throw new InvalidOperationException(
                                "测试应用启动异常。");
                        }

                        return new PluginManager(
                            logService,
                            pluginDirectory,
                            pluginContext,
                            resolvedConfigService);
                    });
            });

        try
        {
            var exception = Assert.Throws<InvalidOperationException>(
                context.Service.Start);

            Assert.Equal("测试应用启动异常。", exception.Message);
            Assert.False(context.Service.IsStarted);

            context.Service.Start();

            Assert.True(context.Service.IsStarted);
            Assert.Equal(2, startAttempts);
            Assert.NotNull(context.Service.PluginService);
        }
        finally
        {
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task Start_WhenCalledTwice_ReportsExplicitError()
    {
        var context = CreateContext();

        try
        {
            context.Service.Start();

            var exception = Assert.Throws<InvalidOperationException>(
                context.Service.Start);

            Assert.Contains("已经启动", exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task Start_WritesLifecycleLogsBeforePluginLoading()
    {
        var context = CreateContext(
            (logService, configService, pluginDirectory) =>
                new AppStartupService(
                    logService,
                    pluginDirectory,
                    configService,
                    (pluginContext, resolvedConfigService) =>
                    {
                        Assert.Same(configService, resolvedConfigService);
                        logService.Info("测试：插件管理器工厂已调用。");
                        return new PluginManager(
                            logService,
                            pluginDirectory,
                            pluginContext,
                            resolvedConfigService);
                    }));

        try
        {
            context.Service.Start();

            var messages = context.LogService.InfoMessages.ToList();
            var startupLogIndex = messages.FindIndex(
                message => message.Contains(
                    "应用启动服务开始初始化",
                    StringComparison.Ordinal));
            var configLogIndex = messages.FindIndex(
                message => message.Contains(
                    "配置服务已初始化",
                    StringComparison.Ordinal));
            var managerFactoryIndex = messages.FindIndex(
                message => message.Contains(
                    "插件管理器工厂已调用",
                    StringComparison.Ordinal));
            var loadCompletedIndex = messages.FindIndex(
                message => message.Contains(
                    "插件加载阶段已完成",
                    StringComparison.Ordinal));

            Assert.True(startupLogIndex >= 0);
            Assert.True(configLogIndex > startupLogIndex);
            Assert.True(managerFactoryIndex > configLogIndex);
            Assert.True(loadCompletedIndex > managerFactoryIndex);
        }
        finally
        {
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAsync_WhileAutoStartIsRunning_CancelsBatchAndWaitsForCleanup()
    {
        var context = CreateContext();
        context.ConfigService.Values["Plugins.AutoStart.test.running-a"] = "false";
        context.ConfigService.Values["Plugins.AutoStart.test.start-failure"] = "false";
        context.ConfigService.Values["Plugins.AutoStart.test.z.auto-start-recovery"] = "false";
        context.ConfigService.Values[
            $"Plugins.AutoStart.{StartupCancellationPluginId}"] = "true";

        try
        {
            context.Service.Start();
            context.Service.StartAutoStartPlugins();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);

            await WaitForStatusAsync(
                pluginService,
                StartupCancellationPluginId,
                PluginStatus.Starting);

            var stopTask = context.Service.StopAsync();
            await stopTask.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus(StartupCancellationPluginId));
            Assert.Contains(
                context.LogService.InfoMessages,
                message => message.Contains(
                    "插件自动启动已取消",
                    StringComparison.Ordinal));
            Assert.DoesNotContain(
                context.LogService.ErrorMessages,
                message => message.Contains("超时", StringComparison.Ordinal));
        }
        finally
        {
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAsync_WhenCancellationCallbackCompletes_StopsPluginWithoutTimeout()
    {
        var context = CreateContext();
        var callbackCount = 0;
        var autoStartCancellation = GetAutoStartCancellation(context.Service);
        var plugin = new CancellationCallbackPlugin(
            "test.shutdown.cancellation-callback",
            autoStartCancellation.Token,
            () => Interlocked.Increment(ref callbackCount));

        try
        {
            context.Service.Start();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);
            Assert.True(pluginService.AddPlugin(plugin));
            Assert.True(await pluginService.StartPluginAsync(plugin.Id));

            await context.Service.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(1, Volatile.Read(ref callbackCount));
            Assert.Equal(1, plugin.StopCount);
            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus(plugin.Id));
            Assert.DoesNotContain(
                context.LogService.ErrorMessages,
                message => message.Contains("超时", StringComparison.Ordinal));
        }
        finally
        {
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAsync_WhenCancellationCallbackBlocks_StartsStoppingAndEndsWithinBudget()
    {
        var shutdownTimeout = TimeSpan.FromMilliseconds(300);
        var context = CreateContext(
            (logService, configService, pluginDirectory) => new AppStartupService(
                logService,
                pluginDirectory,
                configService,
                shutdownTimeout: shutdownTimeout));
        var autoStartCancellation = GetAutoStartCancellation(context.Service);
        var plugin = new BlockingCancellationCallbackPlugin(
            "test.shutdown.blocking-cancellation-callback",
            autoStartCancellation.Token);

        try
        {
            context.Service.Start();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);
            Assert.True(pluginService.AddPlugin(plugin));
            Assert.True(await pluginService.StartPluginAsync(plugin.Id));

            var stopwatch = Stopwatch.StartNew();
            await context.Service.StopAsync().WaitAsync(TimeSpan.FromSeconds(3));
            stopwatch.Stop();

            Assert.True(
                stopwatch.Elapsed < TimeSpan.FromSeconds(2),
                $"退出等待超过总预算过多：{stopwatch.Elapsed}。");
            await plugin.CallbackStarted.WaitAsync(TimeSpan.FromSeconds(1));
            Assert.Equal(1, plugin.StopCount);
            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus(plugin.Id));
            Assert.Contains(
                context.LogService.ErrorMessages,
                message => message.Contains("退出等待超时", StringComparison.Ordinal)
                    && message.Contains(
                        "取消自动启动任务尚未结束：是",
                        StringComparison.Ordinal));
        }
        finally
        {
            plugin.ReleaseCancellationCallback();
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAsync_WhenCancellationCallbackBlocks_ObservesCompletionAndDisposesSource()
    {
        var shutdownTimeout = TimeSpan.FromMilliseconds(300);
        var context = CreateContext(
            (logService, configService, pluginDirectory) => new AppStartupService(
                logService,
                pluginDirectory,
                configService,
                shutdownTimeout: shutdownTimeout));
        var autoStartCancellation = GetAutoStartCancellation(context.Service);
        var plugin = new BlockingCancellationCallbackPlugin(
            "test.shutdown.released-cancellation-callback",
            autoStartCancellation.Token);

        try
        {
            context.Service.Start();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);
            Assert.True(pluginService.AddPlugin(plugin));
            Assert.True(await pluginService.StartPluginAsync(plugin.Id));

            await context.Service.StopAsync().WaitAsync(TimeSpan.FromSeconds(3));
            await plugin.CallbackStarted.WaitAsync(TimeSpan.FromSeconds(1));
            var cancellationTask =
                GetAutoStartCancellationTask(context.Service);

            Assert.False(cancellationTask.IsCompleted);

            // 模拟应用在超时后继续 Dispose；令牌源必须等后台取消任务结束后释放。
            context.Service.Dispose();
            plugin.ReleaseCancellationCallback();

            await cancellationTask.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.True(cancellationTask.IsCompletedSuccessfully);
            await plugin.CallbackCompleted.WaitAsync(TimeSpan.FromSeconds(1));
            await WaitForCancellationDisposalAsync(autoStartCancellation);
        }
        finally
        {
            plugin.ReleaseCancellationCallback();
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAsync_WhenCancellationCallbackThrows_LogsAndStopsOtherPlugins()
    {
        var context = CreateContext();
        var autoStartCancellation = GetAutoStartCancellation(context.Service);
        var exceptionPlugin = new CancellationCallbackPlugin(
            "test.shutdown.throwing-cancellation-callback",
            autoStartCancellation.Token,
            () => throw new InvalidOperationException(
                "测试取消回调异常。"));
        var otherPlugin =
            new RecordingStopPlugin("test.shutdown.after-callback-exception");

        try
        {
            context.Service.Start();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);
            Assert.True(pluginService.AddPlugin(exceptionPlugin));
            Assert.True(pluginService.AddPlugin(otherPlugin));
            Assert.True(await pluginService.StartPluginAsync(exceptionPlugin.Id));
            Assert.True(await pluginService.StartPluginAsync(otherPlugin.Id));

            await context.Service.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus(exceptionPlugin.Id));
            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus(otherPlugin.Id));
            Assert.Equal(1, exceptionPlugin.StopCount);
            Assert.Equal(1, otherPlugin.StopCount);
            Assert.Contains(
                context.LogService.ErrorMessages,
                message => message.Contains(
                        "停止应用时取消插件自动启动批次失败",
                        StringComparison.Ordinal)
                    && message.Contains(
                        "测试取消回调异常",
                        StringComparison.Ordinal));
        }
        finally
        {
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAsync_AfterAutoStartCompletes_StopsAutoStartedPlugin()
    {
        var context = CreateContext();
        context.ConfigService.Values["Plugins.AutoStart.test.start-failure"] = "false";
        context.ConfigService.Values["Plugins.AutoStart.test.z.auto-start-recovery"] = "false";

        try
        {
            context.Service.Start();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);

            context.Service.StartAutoStartPlugins();
            await WaitForStatusAsync(
                pluginService,
                "test.running-a",
                PluginStatus.Running);

            var stopwatch = Stopwatch.StartNew();
            await context.Service.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
            stopwatch.Stop();

            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus("test.running-a"));
            Assert.True(
                stopwatch.Elapsed < TimeSpan.FromSeconds(5),
                $"退出等待耗时过长：{stopwatch.Elapsed}。");
            Assert.DoesNotContain(
                context.LogService.ErrorMessages,
                message => message.Contains("超时", StringComparison.Ordinal));
        }
        finally
        {
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAsync_WhenAutoStartAndStopHang_EndsWithinTotalBudgetAndKeepsRealState()
    {
        var shutdownTimeout = TimeSpan.FromMilliseconds(300);
        var context = CreateContext(
            (logService, configService, pluginDirectory) => new AppStartupService(
                logService,
                pluginDirectory,
                configService,
                shutdownTimeout: shutdownTimeout));
        context.ConfigService.Values["Plugins.AutoStart.test.running-a"] = "false";
        context.ConfigService.Values["Plugins.AutoStart.test.start-failure"] = "false";
        context.ConfigService.Values["Plugins.AutoStart.test.z.auto-start-recovery"] = "false";

        var unresponsivePlugin =
            new UnresponsiveAutoStartPlugin("test.shutdown.unresponsive-start");
        var hangingStopPlugin =
            new HangingStopPlugin("test.shutdown.hanging-stop");

        try
        {
            context.Service.Start();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);
            Assert.True(pluginService.AddPlugin(hangingStopPlugin));
            Assert.True(pluginService.AddPlugin(unresponsivePlugin));
            Assert.True(await pluginService.StartPluginAsync(hangingStopPlugin.Id));

            context.Service.StartAutoStartPlugins();
            await unresponsivePlugin.StartEntered.WaitAsync(TimeSpan.FromSeconds(3));
            await WaitForStatusAsync(
                pluginService,
                unresponsivePlugin.Id,
                PluginStatus.Starting);

            var firstStopTask = context.Service.StopAsync();
            var secondStopTask = context.Service.StopAsync();
            Assert.Same(firstStopTask, secondStopTask);

            var stopwatch = Stopwatch.StartNew();
            await firstStopTask.WaitAsync(TimeSpan.FromSeconds(3));
            stopwatch.Stop();

            Assert.True(
                stopwatch.Elapsed < TimeSpan.FromSeconds(2),
                $"退出等待超过总预算过多：{stopwatch.Elapsed}。");
            Assert.Equal(
                PluginStatus.Starting,
                pluginService.GetPluginStatus(unresponsivePlugin.Id));
            Assert.Equal(
                PluginStatus.Stopping,
                pluginService.GetPluginStatus(hangingStopPlugin.Id));
            Assert.Equal(0, unresponsivePlugin.StopCount);
            Assert.Equal(1, hangingStopPlugin.StopCount);

            Assert.Contains(
                context.LogService.ErrorMessages,
                message => message.Contains("退出等待超时", StringComparison.Ordinal)
                    && message.Contains(
                        "自动启动任务尚未结束：是",
                        StringComparison.Ordinal)
                    && message.Contains(
                        "插件停止任务尚未结束：是",
                        StringComparison.Ordinal)
                    && message.Contains(
                        "仍处于 Starting 的插件",
                        StringComparison.Ordinal)
                    && message.Contains(
                        "仍处于 Stopping 的插件",
                        StringComparison.Ordinal)
                    && message.Contains(
                        unresponsivePlugin.Id,
                        StringComparison.Ordinal)
                    && message.Contains(
                        hangingStopPlugin.Id,
                        StringComparison.Ordinal));

            context.Service.Dispose();
            var autoStartCancellation = GetAutoStartCancellation(context.Service);
            Assert.Null(Record.Exception(() => autoStartCancellation.Cancel()));

            hangingStopPlugin.ReleaseStop();
            await WaitForStatusAsync(
                pluginService,
                hangingStopPlugin.Id,
                PluginStatus.Stopped);

            unresponsivePlugin.ReleaseStart();
            await WaitForStatusAsync(
                pluginService,
                unresponsivePlugin.Id,
                PluginStatus.Stopped);
            Assert.True(unresponsivePlugin.StopCount >= 1);

            await WaitForCancellationDisposalAsync(autoStartCancellation);
        }
        finally
        {
            hangingStopPlugin.ReleaseStop();
            unresponsivePlugin.ReleaseStart();
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAsync_WhenStopBlocksSynchronously_EndsWaitWithinBudget()
    {
        var shutdownTimeout = TimeSpan.FromMilliseconds(300);
        var context = CreateContext(
            (logService, configService, pluginDirectory) => new AppStartupService(
                logService,
                pluginDirectory,
                configService,
                shutdownTimeout: shutdownTimeout));
        var plugin = new SynchronouslyHangingStopPlugin(
            "test.shutdown.synchronously-hanging");

        try
        {
            context.Service.Start();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);
            Assert.True(pluginService.AddPlugin(plugin));
            Assert.True(await pluginService.StartPluginAsync(plugin.Id));

            var stopwatch = Stopwatch.StartNew();
            await context.Service.StopAsync().WaitAsync(TimeSpan.FromSeconds(3));
            stopwatch.Stop();

            Assert.True(
                stopwatch.Elapsed < TimeSpan.FromSeconds(2),
                $"退出等待超过总预算过多：{stopwatch.Elapsed}。");
            Assert.Equal(
                PluginStatus.Stopping,
                pluginService.GetPluginStatus(plugin.Id));
            Assert.Equal(1, plugin.StopCount);
            Assert.Contains(
                context.LogService.ErrorMessages,
                message => message.Contains("退出等待超时", StringComparison.Ordinal));

            plugin.ReleaseStop();
            await WaitForStatusAsync(
                pluginService,
                plugin.Id,
                PluginStatus.Stopped);
        }
        finally
        {
            plugin.ReleaseStop();
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAsync_IsolatesPluginFailureAndStopsFollowingPlugins()
    {
        var context = CreateContext();

        try
        {
            context.Service.Start();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);

            Assert.True(await pluginService.StartPluginAsync("test.running-a"));
            Assert.True(await pluginService.StartPluginAsync("test.running-b"));
            Assert.True(await pluginService.StartPluginAsync(StopFailurePluginId));
            Assert.True(await pluginService.StartPluginAsync("test.z.auto-start-recovery"));

            var firstStopTask = context.Service.StopAsync();
            var secondStopTask = context.Service.StopAsync();

            Assert.Same(firstStopTask, secondStopTask);
            await firstStopTask.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus("test.running-a"));
            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus("test.running-b"));
            Assert.Equal(
                PluginStatus.Faulted,
                pluginService.GetPluginStatus(StopFailurePluginId));
            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus("test.z.auto-start-recovery"));
            Assert.Contains(
                context.LogService.ErrorMessages,
                message => message.Contains(
                    "测试停止失败",
                    StringComparison.Ordinal));

            Assert.True(await pluginService.StopPluginAsync(StopFailurePluginId));
        }
        finally
        {
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public void ShutdownTimeout_DefaultsToTenSeconds()
    {
        Assert.Equal(
            TimeSpan.FromSeconds(10),
            AppStartupService.DefaultShutdownTimeout);
    }

    [Fact]
    public async Task StopAsync_WhenAllPluginsStopNormally_StopsEveryPlugin()
    {
        var context = CreateContext(
            (logService, configService, pluginDirectory) => new AppStartupService(
                logService,
                pluginDirectory,
                configService,
                shutdownTimeout: TimeSpan.FromSeconds(5)));

        try
        {
            context.Service.Start();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);
            var firstPlugin = new RecordingStopPlugin("test.shutdown.normal-a");
            var secondPlugin = new RecordingStopPlugin("test.shutdown.normal-b");
            Assert.True(pluginService.AddPlugin(firstPlugin));
            Assert.True(pluginService.AddPlugin(secondPlugin));
            Assert.True(await pluginService.StartPluginAsync(firstPlugin.Id));
            Assert.True(await pluginService.StartPluginAsync(secondPlugin.Id));

            await context.Service.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus(firstPlugin.Id));
            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus(secondPlugin.Id));
            Assert.Equal(1, firstPlugin.StopCount);
            Assert.Equal(1, secondPlugin.StopCount);
            Assert.DoesNotContain(
                context.LogService.ErrorMessages,
                message => message.Contains("超时", StringComparison.Ordinal));
        }
        finally
        {
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAsync_LogsHostCompletionAfterPluginStopCompletes()
    {
        var context = CreateContext();

        try
        {
            context.Service.Start();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);
            var plugin = new RecordingStopPlugin("test.shutdown.log-order");
            Assert.True(pluginService.AddPlugin(plugin));
            Assert.True(await pluginService.StartPluginAsync(plugin.Id));

            await context.Service.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

            var messages = context.LogService.InfoMessages.ToList();
            var pluginStoppedIndex = messages.FindIndex(
                message => message.Contains(
                    $"插件停止成功：{plugin.Id}",
                    StringComparison.Ordinal));
            var hostCompletedIndex = messages.FindIndex(
                message => message.Contains(
                    "应用启动服务停止流程完成",
                    StringComparison.Ordinal));

            Assert.True(pluginStoppedIndex >= 0);
            Assert.True(hostCompletedIndex > pluginStoppedIndex);
        }
        finally
        {
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAsync_WhenPluginStopTimesOut_EndsExitWaitWithoutMarkingPluginStopped()
    {
        var shutdownTimeout = TimeSpan.FromMilliseconds(300);
        var context = CreateContext(
            (logService, configService, pluginDirectory) => new AppStartupService(
                logService,
                pluginDirectory,
                configService,
                shutdownTimeout: shutdownTimeout));
        HangingStopPlugin? hangingPlugin = null;

        try
        {
            context.Service.Start();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);

            // Id 排在正常插件之前，用于验证挂起的停止不会阻塞其他插件。
            hangingPlugin = new HangingStopPlugin("test.shutdown.a-hanging");
            var normalPlugin = new RecordingStopPlugin("test.shutdown.b-normal");
            Assert.True(pluginService.AddPlugin(hangingPlugin));
            Assert.True(pluginService.AddPlugin(normalPlugin));
            Assert.True(await pluginService.StartPluginAsync(hangingPlugin.Id));
            Assert.True(await pluginService.StartPluginAsync(normalPlugin.Id));

            var stopwatch = Stopwatch.StartNew();
            await context.Service.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
            stopwatch.Stop();

            Assert.True(
                stopwatch.Elapsed < TimeSpan.FromSeconds(5),
                $"退出等待耗时过长：{stopwatch.Elapsed}。");
            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus(normalPlugin.Id));
            Assert.Equal(1, normalPlugin.StopCount);
            Assert.Equal(
                PluginStatus.Stopping,
                pluginService.GetPluginStatus(hangingPlugin.Id));
            Assert.Equal(1, hangingPlugin.StopCount);
            Assert.Contains(
                context.LogService.ErrorMessages,
                message => message.Contains("超时", StringComparison.Ordinal));

            // 超时后没有取消停止任务：释放后插件仍能完成停止。
            hangingPlugin.ReleaseStop();
            await WaitForStatusAsync(
                pluginService,
                hangingPlugin.Id,
                PluginStatus.Stopped);
        }
        finally
        {
            hangingPlugin?.ReleaseStop();
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAsync_CalledRepeatedly_DoesNotStopPluginsAgain()
    {
        var context = CreateContext();

        try
        {
            context.Service.Start();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);
            var plugin = new RecordingStopPlugin("test.shutdown.repeat");
            Assert.True(pluginService.AddPlugin(plugin));
            Assert.True(await pluginService.StartPluginAsync(plugin.Id));

            var firstStopTask = context.Service.StopAsync();
            var secondStopTask = context.Service.StopAsync();
            Assert.Same(firstStopTask, secondStopTask);

            await firstStopTask.WaitAsync(TimeSpan.FromSeconds(5));

            var thirdStopTask = context.Service.StopAsync();
            Assert.Same(firstStopTask, thirdStopTask);
            await thirdStopTask;

            Assert.Equal(1, plugin.StopCount);
            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus(plugin.Id));
        }
        finally
        {
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAsync_WhenStopsFinishWithinTimeout_DoesNotLogTimeout()
    {
        var context = CreateContext(
            (logService, configService, pluginDirectory) => new AppStartupService(
                logService,
                pluginDirectory,
                configService,
                shutdownTimeout: TimeSpan.FromSeconds(2)));

        try
        {
            context.Service.Start();
            var pluginService = Assert.IsAssignableFrom<IPluginService>(
                context.Service.PluginService);
            var plugin = new RecordingStopPlugin(
                "test.shutdown.within-timeout",
                TimeSpan.FromMilliseconds(100));
            Assert.True(pluginService.AddPlugin(plugin));
            Assert.True(await pluginService.StartPluginAsync(plugin.Id));

            await context.Service.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus(plugin.Id));
            Assert.Equal(1, plugin.StopCount);
            Assert.DoesNotContain(
                context.LogService.ErrorMessages,
                message => message.Contains("超时", StringComparison.Ordinal));
        }
        finally
        {
            await context.Service.StopAsync();
            context.Service.Dispose();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public void Dispose_IsIdempotentAndPreventsFurtherStart()
    {
        var context = CreateContext();

        try
        {
            context.Service.Dispose();
            context.Service.Dispose();

            Assert.Throws<ObjectDisposedException>(context.Service.Start);
        }
        finally
        {
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    private static TestContext CreateContext(
        Func<TestLogService, TestConfigService, string, AppStartupService>?
            serviceFactory = null)
    {
        var testDirectory = Path.Combine(
            Path.GetTempPath(),
            "121MES.Next.AppStartupServiceTests",
            Guid.NewGuid().ToString("N"));
        var pluginDirectory = Path.Combine(testDirectory, "Plugins");
        var pluginPackageDirectory = Path.Combine(
            pluginDirectory,
            "TestPlugins");
        Directory.CreateDirectory(pluginPackageDirectory);

        var sourceAssemblyPath = Path.Combine(
            AppContext.BaseDirectory,
            "121MES.TestPlugins.dll");
        var targetAssemblyPath = Path.Combine(
            pluginPackageDirectory,
            "121MES.TestPlugins.dll");
        File.Copy(sourceAssemblyPath, targetAssemblyPath);

        var sourceDepsPath = Path.ChangeExtension(
            sourceAssemblyPath,
            ".deps.json");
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
        var configService = new TestConfigService();
        var service = serviceFactory is null
            ? new AppStartupService(
                logService,
                pluginDirectory,
                configService)
            : serviceFactory(logService, configService, pluginDirectory);

        return new TestContext(
            service,
            logService,
            configService,
            pluginDirectory,
            testDirectory);
    }

    private static async Task WaitForStatusAsync(
        IPluginService pluginService,
        string pluginId,
        PluginStatus expectedStatus)
    {
        var timeout = DateTime.UtcNow.AddSeconds(5);

        while (DateTime.UtcNow < timeout)
        {
            if (pluginService.GetPluginStatus(pluginId) == expectedStatus)
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.Fail(
            $"插件“{pluginId}”未进入预期状态“{expectedStatus}”。");
    }

    private static async Task WaitForCancellationDisposalAsync(
        CancellationTokenSource autoStartCancellation)
    {
        var timeout = DateTime.UtcNow.AddSeconds(5);

        while (DateTime.UtcNow < timeout)
        {
            try
            {
                autoStartCancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.Fail("自动启动取消令牌源未在预期时间内释放。");
    }

    private static CancellationTokenSource GetAutoStartCancellation(
        AppStartupService service)
    {
        var field = typeof(AppStartupService).GetField(
            "_autoStartCancellation",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(
                "无法定位自动启动取消令牌源。");

        return (CancellationTokenSource)(field.GetValue(service)
            ?? throw new InvalidOperationException("自动启动取消令牌源为空。"));
    }

    private static Task GetAutoStartCancellationTask(
        AppStartupService service)
    {
        var field = typeof(AppStartupService).GetField(
            "_autoStartCancellationRunTask",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(
                "无法定位后台自动启动取消任务。");

        return (Task)(field.GetValue(service)
            ?? throw new InvalidOperationException("后台自动启动取消任务为空。"));
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
            // 非 Collectible 程序集仍可能占用测试 DLL。
        }
        catch (UnauthorizedAccessException)
        {
            // 临时目录可在进程退出后清理。
        }
    }

    private sealed class TestContext
    {
        public TestContext(
            AppStartupService service,
            TestLogService logService,
            TestConfigService configService,
            string pluginDirectory,
            string testDirectory)
        {
            Service = service;
            LogService = logService;
            ConfigService = configService;
            PluginDirectory = pluginDirectory;
            TestDirectory = testDirectory;
        }

        public AppStartupService Service { get; }

        public TestLogService LogService { get; }

        public TestConfigService ConfigService { get; }

        public string PluginDirectory { get; }

        public string TestDirectory { get; }
    }

    private sealed class TestLogService : ILogService
    {
        private readonly object _syncRoot = new();
        private readonly List<string> _infoMessages = [];
        private readonly List<string> _errorMessages = [];

        public IReadOnlyList<string> InfoMessages
        {
            get
            {
                lock (_syncRoot)
                {
                    return _infoMessages.ToArray();
                }
            }
        }

        public IReadOnlyList<string> ErrorMessages
        {
            get
            {
                lock (_syncRoot)
                {
                    return _errorMessages.ToArray();
                }
            }
        }

        public void Info(string message)
        {
            lock (_syncRoot)
            {
                _infoMessages.Add(message);
            }
        }

        public void Error(string message)
        {
            lock (_syncRoot)
            {
                _errorMessages.Add(message);
            }
        }

        public void Error(Exception exception)
        {
            Error(exception.ToString());
        }

        public void Error(string message, Exception exception)
        {
            Error($"{message} {exception}");
        }
    }

    private sealed class TestConfigService : IConfigService
    {
        public Dictionary<string, string> Values { get; } =
            new(StringComparer.Ordinal);

        public string GetString(string key, string defaultValue)
        {
            return Values.TryGetValue(key, out var value)
                ? value
                : defaultValue;
        }

        public bool SaveString(string key, string value)
        {
            Values[key] = value;
            return true;
        }
    }

    private sealed class UnresponsiveAutoStartPlugin(string id) : IPlugin
    {
        private readonly TaskCompletionSource _startEntered =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _startRelease =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _stopCount;

        public string Id { get; } = id;

        public string Name => Id;

        public bool AutoStart => true;

        public Task StartEntered => _startEntered.Task;

        public int StopCount => Volatile.Read(ref _stopCount);

        public Task StartAsync(CancellationToken cancellationToken)
        {
            // 故意忽略取消令牌，模拟一直卡在启动过程中的插件。
            _startEntered.TrySetResult();
            return _startRelease.Task;
        }

        public Task StopAsync()
        {
            Interlocked.Increment(ref _stopCount);
            return Task.CompletedTask;
        }

        public void ReleaseStart()
        {
            _startRelease.TrySetResult();
        }
    }

    private sealed class RecordingStopPlugin(
        string id,
        TimeSpan stopDelay = default) : IPlugin
    {
        private int _stopCount;

        public string Id { get; } = id;

        public string Name => Id;

        public bool AutoStart => false;

        public int StopCount => Volatile.Read(ref _stopCount);

        public Task StartAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public async Task StopAsync()
        {
            Interlocked.Increment(ref _stopCount);

            if (stopDelay > TimeSpan.Zero)
            {
                await Task.Delay(stopDelay).ConfigureAwait(false);
            }
        }
    }

    private sealed class CancellationCallbackPlugin : IPlugin
    {
        private readonly CancellationToken _callbackCancellation;
        private readonly Action _callback;
        private int _stopCount;

        public CancellationCallbackPlugin(
            string id,
            CancellationToken callbackCancellation,
            Action callback)
        {
            Id = id;
            _callbackCancellation = callbackCancellation;
            _callback = callback;
        }

        public string Id { get; }

        public string Name => Id;

        public bool AutoStart => false;

        public int StopCount => Volatile.Read(ref _stopCount);

        public Task StartAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _callbackCancellation.Register(_callback);
            return Task.CompletedTask;
        }

        public Task StopAsync()
        {
            Interlocked.Increment(ref _stopCount);
            return Task.CompletedTask;
        }
    }

    private sealed class BlockingCancellationCallbackPlugin : IPlugin
    {
        private readonly CancellationToken _callbackCancellation;
        private readonly TaskCompletionSource _callbackStarted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _callbackRelease =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _callbackCompleted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _stopCount;

        public BlockingCancellationCallbackPlugin(
            string id,
            CancellationToken callbackCancellation)
        {
            Id = id;
            _callbackCancellation = callbackCancellation;
        }

        public string Id { get; }

        public string Name => Id;

        public bool AutoStart => false;

        public Task CallbackStarted => _callbackStarted.Task;

        public Task CallbackCompleted => _callbackCompleted.Task;

        public int StopCount => Volatile.Read(ref _stopCount);

        public Task StartAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _callbackCancellation.Register(
                () =>
                {
                    _callbackStarted.TrySetResult();
                    _callbackRelease.Task.GetAwaiter().GetResult();
                    _callbackCompleted.TrySetResult();
                });
            return Task.CompletedTask;
        }

        public Task StopAsync()
        {
            Interlocked.Increment(ref _stopCount);
            return Task.CompletedTask;
        }

        public void ReleaseCancellationCallback()
        {
            _callbackRelease.TrySetResult();
        }
    }

    private sealed class HangingStopPlugin(string id) : IPlugin
    {
        private readonly TaskCompletionSource _stopRelease =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _stopCount;

        public string Id { get; } = id;

        public string Name => Id;

        public bool AutoStart => false;

        public int StopCount => Volatile.Read(ref _stopCount);

        public Task StartAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public async Task StopAsync()
        {
            Interlocked.Increment(ref _stopCount);
            await _stopRelease.Task.ConfigureAwait(false);
        }

        public void ReleaseStop()
        {
            _stopRelease.TrySetResult();
        }
    }

    private sealed class SynchronouslyHangingStopPlugin(string id) : IPlugin
    {
        private readonly TaskCompletionSource _stopRelease =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _stopCount;

        public string Id { get; } = id;

        public string Name => Id;

        public bool AutoStart => false;

        public int StopCount => Volatile.Read(ref _stopCount);

        public Task StartAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public Task StopAsync()
        {
            Interlocked.Increment(ref _stopCount);
            _stopRelease.Task.GetAwaiter().GetResult();
            return Task.CompletedTask;
        }

        public void ReleaseStop()
        {
            _stopRelease.TrySetResult();
        }
    }
}

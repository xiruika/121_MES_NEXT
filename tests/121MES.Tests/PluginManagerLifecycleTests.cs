using System.IO;
using System.Reflection;
using Mes121.App.Services;
using Mes121.App.Services.Plugins;
using Mes121.Contracts;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;
using Xunit;

namespace Mes121.Tests;

public sealed class PluginManagerLifecycleTests
{
    private const string RunningPluginAId = "test.running-a";
    private const string RunningPluginBId = "test.running-b";
    private const string SlowPluginId = "test.slow";
    private const string StartFailurePluginId = "test.start-failure";
    private const string StopFailurePluginId = "test.stop-failure";
    private const string LateStartFailurePluginId = "test.late-start-failure";
    private const string StartupCancellationPluginId = "test.startup-cancellation";
    private const string AutoStartRecoveryPluginId = "test.z.auto-start-recovery";
    private const string HeadlessPluginId = "test.headless";

    [Fact]
    public async Task PluginManager_CanBeUsedThroughPluginServiceInterface()
    {
        var context = CreateManager();

        try
        {
            IPluginService pluginService = context.Manager;
            PluginStatusChangedEventArgs? lastStatusChange = null;
            pluginService.PluginStatusChanged += (_, eventArgs) =>
                lastStatusChange = eventArgs;

            context.Manager.LoadPlugins();

            var plugin = Assert.IsAssignableFrom<IPlugin>(
                pluginService.GetPluginById(RunningPluginAId));
            Assert.Contains(
                pluginService.GetAllPlugins(),
                item => ReferenceEquals(item, plugin));
            Assert.Equal(
                PluginStatus.Loaded,
                pluginService.GetPluginStatus(RunningPluginAId));
            Assert.Null(pluginService.GetPluginError(RunningPluginAId));

            Assert.True(await pluginService.StartPluginAsync(RunningPluginAId));
            Assert.Equal(
                PluginStatus.Running,
                pluginService.GetPluginStatus(RunningPluginAId));
            Assert.Equal(PluginStatus.Running, lastStatusChange?.NewStatus);

            Assert.True(await pluginService.StopPluginAsync(RunningPluginAId));
            Assert.Equal(
                PluginStatus.Stopped,
                pluginService.GetPluginStatus(RunningPluginAId));

            Assert.True(await pluginService.RemovePluginAsync(RunningPluginAId));
            Assert.Null(pluginService.GetPluginById(RunningPluginAId));
            Assert.True(pluginService.AddPlugin(plugin));
            Assert.Equal(
                PluginStatus.Loaded,
                pluginService.GetPluginStatus(RunningPluginAId));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task HeadlessPlugin_CanStartAndStopWithoutView()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();

            var plugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(HeadlessPluginId));
            Assert.Null(plugin.CreateView());
            Assert.Equal(
                PluginStatus.Loaded,
                context.Manager.GetPluginStatus(HeadlessPluginId));

            Assert.True(await context.Manager.StartPluginAsync(HeadlessPluginId));
            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(HeadlessPluginId));
            Assert.True(GetBooleanProperty(plugin, "WorkerRunning"));

            Assert.True(await context.Manager.StopPluginAsync(HeadlessPluginId));
            Assert.Equal(
                PluginStatus.Stopped,
                context.Manager.GetPluginStatus(HeadlessPluginId));
            Assert.False(GetBooleanProperty(plugin, "WorkerRunning"));
            Assert.Equal(1, GetIntProperty(plugin, "StartCount"));
            Assert.Equal(1, GetIntProperty(plugin, "StopCount"));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StatusChanges_RaiseSingleEventForEveryRealTransition()
    {
        var context = CreateManager();
        var events = new List<PluginStatusChangedEventArgs>();
        var eventsLock = new object();

        context.Manager.PluginStatusChanged += (_, eventArgs) =>
        {
            lock (eventsLock)
            {
                events.Add(eventArgs);
            }
        };

        try
        {
            context.Manager.LoadPlugins();

            Assert.True(await context.Manager.StartPluginAsync(RunningPluginAId));
            Assert.True(await context.Manager.StartPluginAsync(RunningPluginAId));
            Assert.True(await context.Manager.StopPluginAsync(RunningPluginAId));
            Assert.True(await context.Manager.StopPluginAsync(RunningPluginAId));

            Assert.False(await context.Manager.StartPluginAsync(StartFailurePluginId));
            Assert.True(await context.Manager.StartPluginAsync(StopFailurePluginId));
            Assert.False(await context.Manager.StopPluginAsync(StopFailurePluginId));

            PluginStatusChangedEventArgs[] snapshot;
            lock (eventsLock)
            {
                snapshot = events.ToArray();
            }

            var runningPluginEvents = snapshot
                .Where(item => item.PluginId == RunningPluginAId)
                .ToArray();
            Assert.Collection(
                runningPluginEvents,
                item => AssertTransition(
                    item,
                    PluginStatus.Loaded,
                    PluginStatus.Starting),
                item => AssertTransition(
                    item,
                    PluginStatus.Starting,
                    PluginStatus.Running),
                item => AssertTransition(
                    item,
                    PluginStatus.Running,
                    PluginStatus.Stopping),
                item => AssertTransition(
                    item,
                    PluginStatus.Stopping,
                    PluginStatus.Stopped));
            Assert.All(runningPluginEvents, item => Assert.Equal("测试插件 A", item.PluginName));

            var startFailureEvents = snapshot
                .Where(item => item.PluginId == StartFailurePluginId)
                .ToArray();
            Assert.Collection(
                startFailureEvents,
                item => AssertTransition(
                    item,
                    PluginStatus.Loaded,
                    PluginStatus.Starting),
                item =>
                {
                    AssertTransition(
                        item,
                        PluginStatus.Starting,
                        PluginStatus.Faulted);
                    Assert.Contains("测试启动失败", item.ErrorMessage, StringComparison.Ordinal);
                });

            var stopFailureEvents = snapshot
                .Where(item => item.PluginId == StopFailurePluginId)
                .ToArray();
            Assert.Collection(
                stopFailureEvents,
                item => AssertTransition(
                    item,
                    PluginStatus.Loaded,
                    PluginStatus.Starting),
                item => AssertTransition(
                    item,
                    PluginStatus.Starting,
                    PluginStatus.Running),
                item => AssertTransition(
                    item,
                    PluginStatus.Running,
                    PluginStatus.Stopping),
                item =>
                {
                    AssertTransition(
                        item,
                        PluginStatus.Stopping,
                        PluginStatus.Faulted);
                    Assert.Contains("测试停止失败", item.ErrorMessage, StringComparison.Ordinal);
                });
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StartAndStop_MultiplePlugins_HandleDuplicateCallsAndWorkers()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();

            Assert.Equal(PluginStatus.Loaded, context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.Equal(PluginStatus.Loaded, context.Manager.GetPluginStatus(RunningPluginBId));
            Assert.Single(
                context.Manager.GetAllPlugins(),
                plugin => plugin.Id == "test.duplicate");

            var pluginA = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginAId));

            var results = await Task.WhenAll(
                context.Manager.StartPluginAsync(RunningPluginAId),
                context.Manager.StartPluginAsync(RunningPluginAId),
                context.Manager.StartPluginAsync(RunningPluginBId));

            Assert.All(results, Assert.True);
            Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(RunningPluginBId));
            Assert.Equal(1, GetIntProperty(pluginA, "StartCount"));
            Assert.True(GetBooleanProperty(pluginA, "WorkerRunning"));

            Assert.True(await context.Manager.StopPluginAsync(RunningPluginAId));
            Assert.Equal(PluginStatus.Stopped, context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.Equal(1, GetIntProperty(pluginA, "StopCount"));
            Assert.False(GetBooleanProperty(pluginA, "WorkerRunning"));

            Assert.True(await context.Manager.StopPluginAsync(RunningPluginAId));
            Assert.Equal(1, GetIntProperty(pluginA, "StopCount"));
        }
        finally
        {
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopAll_WhenOnePluginFails_ContinuesStoppingOtherPlugins()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();

            Assert.True(await context.Manager.StartPluginAsync(RunningPluginAId));
            Assert.True(await context.Manager.StartPluginAsync(RunningPluginBId));
            Assert.True(await context.Manager.StartPluginAsync(StopFailurePluginId));

            await context.Manager.StopAllPluginsAsync();

            Assert.Equal(PluginStatus.Stopped, context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.Equal(PluginStatus.Stopped, context.Manager.GetPluginStatus(RunningPluginBId));
            Assert.Equal(PluginStatus.Faulted, context.Manager.GetPluginStatus(StopFailurePluginId));
            Assert.Contains(
                context.LogService.Errors,
                error => error.Contains(StopFailurePluginId, StringComparison.Ordinal));
            Assert.Contains(
                context.LogService.Errors,
                error => error.Contains("测试停止失败", StringComparison.Ordinal));
            Assert.Contains(
                "测试停止失败",
                context.Manager.GetPluginError(StopFailurePluginId),
                StringComparison.Ordinal);

            var exception = await Record.ExceptionAsync(context.Manager.StopAllPluginsAsync);
            Assert.Null(exception);
        }
        finally
        {
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StartFailure_LogsExceptionAndOtherPluginsCanStillStart()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();

            Assert.False(await context.Manager.StartPluginAsync(StartFailurePluginId));
            Assert.Equal(
                PluginStatus.Faulted,
                context.Manager.GetPluginStatus(StartFailurePluginId));
            Assert.Contains(
                context.LogService.Errors,
                error => error.Contains(StartFailurePluginId, StringComparison.Ordinal));
            Assert.Contains(
                context.LogService.Errors,
                error => error.Contains("测试启动失败", StringComparison.Ordinal));
            Assert.Contains(
                "测试启动失败",
                context.Manager.GetPluginError(StartFailurePluginId),
                StringComparison.Ordinal);

            Assert.True(await context.Manager.StartPluginAsync(RunningPluginAId));
            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(RunningPluginAId));
        }
        finally
        {
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task AutoStart_StartsOnlyMarkedPlugins_IsIdempotentAndIsolatesFailures()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();

            var autoStartPlugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginAId));
            var manualPlugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginBId));
            var failurePlugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(StartFailurePluginId));
            var recoveryPlugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(AutoStartRecoveryPluginId));

            Assert.True(autoStartPlugin.AutoStart);
            Assert.False(manualPlugin.AutoStart);
            Assert.True(failurePlugin.AutoStart);
            Assert.True(recoveryPlugin.AutoStart);

            await context.Manager.StartAutoStartPluginsAsync();

            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.Equal(PluginStatus.Loaded, context.Manager.GetPluginStatus(RunningPluginBId));
            Assert.Equal(
                PluginStatus.Faulted,
                context.Manager.GetPluginStatus(StartFailurePluginId));
            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(AutoStartRecoveryPluginId));
            Assert.Equal(1, GetIntProperty(autoStartPlugin, "StartCount"));
            Assert.Equal(0, GetIntProperty(manualPlugin, "StartCount"));
            Assert.Equal(1, GetIntProperty(failurePlugin, "StartCount"));
            Assert.Equal(1, GetIntProperty(recoveryPlugin, "StartCount"));
            Assert.True(GetBooleanProperty(autoStartPlugin, "WorkerRunning"));
            Assert.True(GetBooleanProperty(recoveryPlugin, "WorkerRunning"));
            Assert.Contains(
                context.LogService.Errors,
                error => error.Contains("插件自动启动失败", StringComparison.Ordinal));

            await context.Manager.StartAutoStartPluginsAsync();

            Assert.Equal(1, GetIntProperty(autoStartPlugin, "StartCount"));
            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.Equal(PluginStatus.Loaded, context.Manager.GetPluginStatus(RunningPluginBId));
            Assert.Equal(
                PluginStatus.Faulted,
                context.Manager.GetPluginStatus(StartFailurePluginId));
            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(AutoStartRecoveryPluginId));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task AutoStartFalsePlugin_CanStartManually_AndAutoStartedPluginsStopOnShutdown()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();
            var autoStartPlugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginAId));
            var manualPlugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginBId));
            var recoveryPlugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(AutoStartRecoveryPluginId));

            await context.Manager.StartAutoStartPluginsAsync();

            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(AutoStartRecoveryPluginId));
            Assert.Equal(PluginStatus.Loaded, context.Manager.GetPluginStatus(RunningPluginBId));

            Assert.True(await context.Manager.StartPluginAsync(RunningPluginBId));
            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(RunningPluginBId));
            Assert.Equal(1, GetIntProperty(manualPlugin, "StartCount"));
            Assert.True(GetBooleanProperty(manualPlugin, "WorkerRunning"));

            await context.Manager.StopAllPluginsAsync();

            Assert.Equal(
                PluginStatus.Stopped,
                context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.Equal(
                PluginStatus.Stopped,
                context.Manager.GetPluginStatus(RunningPluginBId));
            Assert.Equal(
                PluginStatus.Stopped,
                context.Manager.GetPluginStatus(AutoStartRecoveryPluginId));
            Assert.False(GetBooleanProperty(autoStartPlugin, "WorkerRunning"));
            Assert.False(GetBooleanProperty(manualPlugin, "WorkerRunning"));
            Assert.False(GetBooleanProperty(recoveryPlugin, "WorkerRunning"));
        }
        finally
        {
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task AutoStartConfiguration_OverridesDefaults_AndInvalidValueFallsBack()
    {
        var configService = new TestConfigService();
        configService.Values["Plugins.AutoStart.test.running-a"] = "false";
        configService.Values["Plugins.AutoStart.test.running-b"] = "true";
        configService.Values["Plugins.AutoStart.test.start-failure"] = "false";
        configService.Values["Plugins.AutoStart.test.slow"] = "not-a-boolean";
        configService.Values["Plugins.AutoStart.test.z.auto-start-recovery"] = "false";
        var context = CreateManager(configService);

        try
        {
            context.Manager.LoadPlugins();
            var pluginA = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginAId));
            var pluginB = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginBId));
            var failurePlugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(StartFailurePluginId));

            await context.Manager.StartAutoStartPluginsAsync();

            Assert.Equal(PluginStatus.Loaded, context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(RunningPluginBId));
            Assert.Equal(PluginStatus.Loaded, context.Manager.GetPluginStatus(StartFailurePluginId));
            Assert.Equal(PluginStatus.Loaded, context.Manager.GetPluginStatus(SlowPluginId));
            Assert.Equal(
                PluginStatus.Loaded,
                context.Manager.GetPluginStatus(AutoStartRecoveryPluginId));
            Assert.Equal(0, GetIntProperty(pluginA, "StartCount"));
            Assert.Equal(1, GetIntProperty(pluginB, "StartCount"));
            Assert.Equal(0, GetIntProperty(failurePlugin, "StartCount"));
            Assert.Contains(
                context.LogService.Errors,
                error => error.Contains("not-a-boolean", StringComparison.Ordinal)
                    && error.Contains("将使用默认值", StringComparison.Ordinal));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopPluginA_LeavesPluginBRunningAndStopsPluginAWorker()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();

            var pluginA = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginAId));
            var pluginB = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginBId));

            Assert.True(await context.Manager.StartPluginAsync(RunningPluginAId));
            Assert.True(await context.Manager.StartPluginAsync(RunningPluginBId));
            Assert.True(GetBooleanProperty(pluginA, "WorkerRunning"));
            Assert.True(GetBooleanProperty(pluginB, "WorkerRunning"));

            Assert.True(await context.Manager.StopPluginAsync(RunningPluginAId));

            Assert.Equal(PluginStatus.Stopped, context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(RunningPluginBId));
            Assert.False(GetBooleanProperty(pluginA, "WorkerRunning"));
            Assert.True(GetBooleanProperty(pluginB, "WorkerRunning"));
            Assert.Null(context.Manager.GetPluginError(RunningPluginAId));

            // 停止只改变运行状态，插件实例和已加载 DLL 仍保留在管理器中。
            Assert.NotNull(context.Manager.GetPluginById(RunningPluginAId));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task ExternalStartupTokenCancellation_DoesNotCancelRunningPlugin()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();
            var plugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginAId));
            using var startupCancellation = new CancellationTokenSource();

            Assert.True(
                await context.Manager.StartPluginAsync(
                    RunningPluginAId,
                    startupCancellation.Token));

            var runToken = GetRunToken(plugin);
            Assert.True(GetBooleanProperty(plugin, "WorkerRunning"));

            startupCancellation.Cancel();
            await Task.Delay(100);

            Assert.False(runToken.IsCancellationRequested);
            Assert.True(GetBooleanProperty(plugin, "WorkerRunning"));
            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(RunningPluginAId));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopPlugin_CancelsRunTokenAndWaitsForWorkerExit()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();
            var plugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginAId));

            Assert.True(await context.Manager.StartPluginAsync(RunningPluginAId));
            var runToken = GetRunToken(plugin);
            Assert.True(GetBooleanProperty(plugin, "WorkerRunning"));

            Assert.True(await context.Manager.StopPluginAsync(RunningPluginAId));

            Assert.True(runToken.IsCancellationRequested);
            Assert.True(GetBooleanProperty(plugin, "WorkerTaskCompleted"));
            Assert.False(GetBooleanProperty(plugin, "WorkerRunning"));
            Assert.Equal(
                PluginStatus.Stopped,
                context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.Null(GetRetainedRunCancellation(context.Manager, RunningPluginAId));
        }
        finally
        {
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task RestartPlugin_CreatesANewRunToken()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();
            var plugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginAId));

            Assert.True(await context.Manager.StartPluginAsync(RunningPluginAId));
            var firstRunToken = GetRunToken(plugin);
            var firstGeneration = GetIntProperty(plugin, "RunGeneration");

            Assert.True(await context.Manager.StopPluginAsync(RunningPluginAId));
            Assert.True(await context.Manager.StartPluginAsync(RunningPluginAId));

            var secondRunToken = GetRunToken(plugin);
            var secondGeneration = GetIntProperty(plugin, "RunGeneration");

            Assert.True(firstRunToken.IsCancellationRequested);
            Assert.False(secondRunToken.IsCancellationRequested);
            Assert.NotEqual(firstRunToken, secondRunToken);
            Assert.True(secondGeneration > firstGeneration);
            Assert.True(GetBooleanProperty(plugin, "WorkerRunning"));
            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(RunningPluginAId));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopFailure_KeepsRunResourceUntilSuccessfulRetry()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();
            var plugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(StopFailurePluginId));

            Assert.True(await context.Manager.StartPluginAsync(StopFailurePluginId));
            var originalRunCancellation =
                GetRetainedRunCancellation(context.Manager, StopFailurePluginId);
            Assert.NotNull(originalRunCancellation);

            Assert.False(await context.Manager.StopPluginAsync(StopFailurePluginId));

            Assert.Equal(
                PluginStatus.Faulted,
                context.Manager.GetPluginStatus(StopFailurePluginId));
            Assert.Contains(
                context.LogService.Errors,
                error => error.Contains("测试停止失败", StringComparison.Ordinal));
            Assert.Contains(
                "测试停止失败",
                context.Manager.GetPluginError(StopFailurePluginId),
                StringComparison.Ordinal);

            var retainedRunCancellation =
                GetRetainedRunCancellation(context.Manager, StopFailurePluginId);
            Assert.Same(originalRunCancellation, retainedRunCancellation);
            Assert.NotNull(retainedRunCancellation);
            Assert.True(retainedRunCancellation.IsCancellationRequested);

            // 已取消但未释放的 CTS 仍可再次 Cancel；若被提前 Dispose，这里会抛异常。
            Assert.Null(Record.Exception(retainedRunCancellation.Cancel));

            Assert.True(await context.Manager.StopPluginAsync(StopFailurePluginId));
            Assert.Equal(
                PluginStatus.Stopped,
                context.Manager.GetPluginStatus(StopFailurePluginId));
            Assert.Null(GetRetainedRunCancellation(context.Manager, StopFailurePluginId));
            Assert.Equal(2, GetIntProperty(plugin, "StopAttemptCount"));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StopPlugin_OnNeverStartedPlugin_MarksStoppedWithoutInvokingPluginStop()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();
            var plugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginBId));

            Assert.Equal(
                PluginStatus.Loaded,
                context.Manager.GetPluginStatus(RunningPluginBId));
            Assert.True(await context.Manager.StopPluginAsync(RunningPluginBId));

            Assert.Equal(
                PluginStatus.Stopped,
                context.Manager.GetPluginStatus(RunningPluginBId));
            Assert.Equal(0, GetIntProperty(plugin, "StopCount"));
            Assert.Null(context.Manager.GetPluginError(RunningPluginBId));

            // 停止从未启动的插件后仍可正常启动。
            Assert.True(await context.Manager.StartPluginAsync(RunningPluginBId));
            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(RunningPluginBId));
            Assert.True(GetBooleanProperty(plugin, "WorkerRunning"));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StartPlugin_WhenPreviousRunResourcesNotCleaned_CleansUpBeforeNewRun()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();
            var plugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(StopFailurePluginId));

            Assert.True(await context.Manager.StartPluginAsync(StopFailurePluginId));
            var firstRunToken = GetRunToken(plugin);
            var firstGeneration = GetIntProperty(plugin, "RunGeneration");

            // 第一次停止失败，运行资源被保留。
            Assert.False(await context.Manager.StopPluginAsync(StopFailurePluginId));
            Assert.Equal(
                PluginStatus.Faulted,
                context.Manager.GetPluginStatus(StopFailurePluginId));
            Assert.NotNull(
                GetRetainedRunCancellation(context.Manager, StopFailurePluginId));

            // 上一次运行资源未清理时再次启动：先完成清理，再开始新的运行。
            Assert.True(await context.Manager.StartPluginAsync(StopFailurePluginId));

            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(StopFailurePluginId));
            Assert.Equal(2, GetIntProperty(plugin, "StopAttemptCount"));
            Assert.True(GetBooleanProperty(plugin, "WorkerRunning"));
            var secondRunToken = GetRunToken(plugin);
            Assert.NotEqual(firstRunToken, secondRunToken);
            Assert.True(firstRunToken.IsCancellationRequested);
            Assert.False(secondRunToken.IsCancellationRequested);
            Assert.True(GetIntProperty(plugin, "RunGeneration") > firstGeneration);
            Assert.Null(context.Manager.GetPluginError(StopFailurePluginId));
            Assert.Contains(
                context.LogService.InfoMessages,
                message => message.Contains(
                    "遗留运行资源尚未清理",
                    StringComparison.Ordinal));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StartFailure_AfterWorkerCreated_CleansUpWorkerAndRunResources()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();
            var plugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(LateStartFailurePluginId));

            Assert.False(
                await context.Manager.StartPluginAsync(LateStartFailurePluginId));

            Assert.Equal(
                PluginStatus.Faulted,
                context.Manager.GetPluginStatus(LateStartFailurePluginId));
            Assert.Contains(
                "测试启动后期失败",
                context.Manager.GetPluginError(LateStartFailurePluginId),
                StringComparison.Ordinal);
            Assert.Equal(1, GetIntProperty(plugin, "StartCount"));
            Assert.True(GetIntProperty(plugin, "StopCount") >= 1);
            Assert.False(GetBooleanProperty(plugin, "WorkerRunning"));
            Assert.Null(
                GetRetainedRunCancellation(
                    context.Manager,
                    LateStartFailurePluginId));

            // 再次启动仍然失败，状态保持一致，不残留运行资源。
            Assert.False(
                await context.Manager.StartPluginAsync(LateStartFailurePluginId));
            Assert.Equal(
                PluginStatus.Faulted,
                context.Manager.GetPluginStatus(LateStartFailurePluginId));
            Assert.Equal(2, GetIntProperty(plugin, "StartCount"));
            Assert.Null(
                GetRetainedRunCancellation(
                    context.Manager,
                    LateStartFailurePluginId));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task AutoStart_ConfigReadFailureOnRunningPlugin_KeepsRunningAndContinuesOthers()
    {
        var configService = new ThrowingConfigService();
        configService.ThrowingKeys.Add("Plugins.AutoStart.test.running-a");
        var context = CreateManager(configService);

        try
        {
            context.Manager.LoadPlugins();
            var pluginA = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginAId));

            // 先手动启动，使插件处于运行状态。
            Assert.True(await context.Manager.StartPluginAsync(RunningPluginAId));

            await context.Manager.StartAutoStartPluginsAsync();

            // 配置读取失败不影响已运行插件的状态，其他插件继续自动启动。
            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.True(GetBooleanProperty(pluginA, "WorkerRunning"));
            Assert.Equal(
                PluginStatus.Running,
                context.Manager.GetPluginStatus(AutoStartRecoveryPluginId));
            Assert.Contains(
                context.LogService.Errors,
                error => error.Contains(
                    "读取插件“test.running-a”的 AutoStart 设置失败",
                    StringComparison.Ordinal));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task StartupCancellation_EndsOperationAndCleansUpWorker()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();
            var plugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(StartupCancellationPluginId));
            using var startupCancellation = new CancellationTokenSource();

            var startTask = context.Manager.StartPluginAsync(
                StartupCancellationPluginId,
                startupCancellation.Token);

            var startEntered = (Task)(GetProperty(plugin, "StartEntered")
                .GetValue(plugin)
                ?? throw new InvalidOperationException("无法读取属性：StartEntered"));
            await startEntered.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(
                PluginStatus.Starting,
                context.Manager.GetPluginStatus(StartupCancellationPluginId));

            var runToken = GetRunToken(plugin);
            startupCancellation.Cancel();

            Assert.False(await startTask.WaitAsync(TimeSpan.FromSeconds(3)));
            Assert.True(runToken.IsCancellationRequested);
            Assert.False(GetBooleanProperty(plugin, "WorkerRunning"));
            Assert.True(GetIntProperty(plugin, "StopCount") >= 1);
            Assert.Equal(
                PluginStatus.Stopped,
                context.Manager.GetPluginStatus(StartupCancellationPluginId));
            Assert.Null(context.Manager.GetPluginError(StartupCancellationPluginId));
            Assert.Null(
                GetRetainedRunCancellation(
                    context.Manager,
                    StartupCancellationPluginId));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task RemoveAndAddPlugin_RemovesActiveRegistrationAndResetsStatusToLoaded()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();

            var plugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(RunningPluginAId));
            Assert.True(await context.Manager.StartPluginAsync(RunningPluginAId));
            Assert.True(GetBooleanProperty(plugin, "WorkerRunning"));

            Assert.True(await context.Manager.RemovePluginAsync(RunningPluginAId));
            Assert.Null(context.Manager.GetPluginById(RunningPluginAId));
            Assert.Null(context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.DoesNotContain(
                context.Manager.GetAllPlugins(),
                item => item.Id == RunningPluginAId);
            Assert.False(GetBooleanProperty(plugin, "WorkerRunning"));
            Assert.False(await context.Manager.StartPluginAsync(RunningPluginAId));

            Assert.True(context.Manager.AddPlugin(plugin));
            Assert.Same(plugin, context.Manager.GetPluginById(RunningPluginAId));
            Assert.Equal(PluginStatus.Loaded, context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.False(GetBooleanProperty(plugin, "WorkerRunning"));
            Assert.True(await context.Manager.StartPluginAsync(RunningPluginAId));
            Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(RunningPluginAId));
            Assert.True(GetBooleanProperty(plugin, "WorkerRunning"));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task RemovePlugin_WhenStopFails_KeepsRegistration()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();

            var plugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(StopFailurePluginId));
            Assert.True(await context.Manager.StartPluginAsync(StopFailurePluginId));

            Assert.False(await context.Manager.RemovePluginAsync(StopFailurePluginId));
            Assert.Same(plugin, context.Manager.GetPluginById(StopFailurePluginId));
            Assert.Equal(
                PluginStatus.Faulted,
                context.Manager.GetPluginStatus(StopFailurePluginId));
            Assert.Contains(
                "测试停止失败",
                context.Manager.GetPluginError(StopFailurePluginId),
                StringComparison.Ordinal);
        }
        finally
        {
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task RemovePlugin_AfterFailedStop_CanRetryAndRemove()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();

            var plugin = Assert.IsAssignableFrom<IPlugin>(
                context.Manager.GetPluginById(StopFailurePluginId));
            Assert.True(await context.Manager.StartPluginAsync(StopFailurePluginId));

            Assert.False(await context.Manager.RemovePluginAsync(StopFailurePluginId));
            Assert.Same(
                plugin,
                context.Manager.GetPluginById(StopFailurePluginId));
            Assert.Equal(
                PluginStatus.Faulted,
                context.Manager.GetPluginStatus(StopFailurePluginId));

            Assert.True(await context.Manager.RemovePluginAsync(StopFailurePluginId));
            Assert.Null(context.Manager.GetPluginById(StopFailurePluginId));
            Assert.Null(context.Manager.GetPluginStatus(StopFailurePluginId));
            Assert.Equal(2, GetIntProperty(plugin, "StopAttemptCount"));
        }
        finally
        {
            await context.Manager.StopAllPluginsAsync();
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    [Fact]
    public async Task SlowPlugin_ExposesStartingRunningStoppingAndStoppedStates()
    {
        var context = CreateManager();

        try
        {
            context.Manager.LoadPlugins();

            var startTask = context.Manager.StartPluginAsync(SlowPluginId);
            await WaitForStatusAsync(context.Manager, SlowPluginId, PluginStatus.Starting);

            Assert.True(await startTask);
            Assert.Equal(PluginStatus.Running, context.Manager.GetPluginStatus(SlowPluginId));

            var stopTask = context.Manager.StopPluginAsync(SlowPluginId);
            await WaitForStatusAsync(context.Manager, SlowPluginId, PluginStatus.Stopping);

            Assert.True(await stopTask);
            Assert.Equal(PluginStatus.Stopped, context.Manager.GetPluginStatus(SlowPluginId));
        }
        finally
        {
            TryDeleteDirectory(context.TestDirectory);
        }
    }

    private static (PluginManager Manager, TestLogService LogService, string TestDirectory)
        CreateManager(IConfigService? configService = null)
    {
        var testDirectory = Path.Combine(
            Path.GetTempPath(),
            "121MES.Next.PluginTests",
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
        var manager = new PluginManager(
            logService,
            pluginDirectory,
            configService: configService);
        return (manager, logService, testDirectory);
    }

    private static async Task WaitForStatusAsync(
        PluginManager manager,
        string id,
        PluginStatus expectedStatus)
    {
        var timeout = DateTime.UtcNow.AddSeconds(3);

        while (DateTime.UtcNow < timeout)
        {
            if (manager.GetPluginStatus(id) == expectedStatus)
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.Fail($"插件“{id}”未进入预期状态“{expectedStatus}”。");
    }

    private static void AssertTransition(
        PluginStatusChangedEventArgs eventArgs,
        PluginStatus oldStatus,
        PluginStatus newStatus)
    {
        Assert.Equal(oldStatus, eventArgs.OldStatus);
        Assert.Equal(newStatus, eventArgs.NewStatus);
        Assert.False(string.IsNullOrWhiteSpace(eventArgs.PluginName));
    }

    private static int GetIntProperty(IPlugin plugin, string propertyName)
    {
        return (int)(GetProperty(plugin, propertyName).GetValue(plugin)
            ?? throw new InvalidOperationException($"无法读取属性：{propertyName}"));
    }

    private static bool GetBooleanProperty(IPlugin plugin, string propertyName)
    {
        return (bool)(GetProperty(plugin, propertyName).GetValue(plugin)
            ?? throw new InvalidOperationException($"无法读取属性：{propertyName}"));
    }

    private static CancellationToken GetRunToken(IPlugin plugin)
    {
        return (CancellationToken)(GetProperty(plugin, "RunToken").GetValue(plugin)
            ?? throw new InvalidOperationException("无法读取插件运行令牌。"));
    }

    private static CancellationTokenSource? GetRetainedRunCancellation(
        PluginManager manager,
        string pluginId)
    {
        var registryField = typeof(PluginManager).GetField(
            "_registry",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("无法定位插件注册表对象。");
        var registry = registryField.GetValue(manager) as PluginRegistry
            ?? throw new InvalidOperationException("无法读取插件注册表对象。");
        var registration = registry.GetRegistration(pluginId)
            ?? throw new InvalidOperationException($"无法定位插件注册信息：{pluginId}");
        var cancellationField = registration.GetType().GetField(
            "_runCancellation",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("无法定位插件运行令牌字段。");

        return cancellationField.GetValue(registration) as CancellationTokenSource;
    }

    private static PropertyInfo GetProperty(IPlugin plugin, string propertyName)
    {
        return plugin.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)
            ?? throw new InvalidOperationException($"属性不存在：{propertyName}");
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
        private readonly object _syncRoot = new();
        private readonly List<string> _errors = [];
        private readonly List<string> _infoMessages = [];

        public IReadOnlyList<string> Errors
        {
            get
            {
                lock (_syncRoot)
                {
                    return _errors.ToArray();
                }
            }
        }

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
                _errors.Add(message);
            }
        }

        public void Error(Exception exception)
        {
            Error(exception.Message);
        }

        public void Error(string message, Exception exception)
        {
            Error($"{message} {exception.Message}");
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

    private sealed class ThrowingConfigService : IConfigService
    {
        private readonly TestConfigService _inner = new();

        public HashSet<string> ThrowingKeys { get; } =
            new(StringComparer.Ordinal);

        public string GetString(string key, string defaultValue)
        {
            if (ThrowingKeys.Contains(key))
            {
                throw new InvalidOperationException($"测试配置读取失败：{key}");
            }

            return _inner.GetString(key, defaultValue);
        }

        public bool SaveString(string key, string value)
        {
            return _inner.SaveString(key, value);
        }
    }
}

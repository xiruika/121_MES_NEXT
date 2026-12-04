using System.IO;
using System.Reflection;
using Mes121.App.Services;
using Mes121.Contracts;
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
        CreateManager()
    {
        var testDirectory = Path.Combine(
            Path.GetTempPath(),
            "121MES.Next.PluginTests",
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

        public void Info(string message)
        {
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
}

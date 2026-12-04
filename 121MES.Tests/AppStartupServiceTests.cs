using System.IO;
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
        }
        finally
        {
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
}

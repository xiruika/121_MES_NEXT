using System.IO;
using Mes121.App.Services;
using Mes121.App.Services.Plugins;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;
using Xunit;

namespace Mes121.Tests;

public sealed class PluginContextTests
{
    [Fact]
    public async Task PluginManager_InjectsHostContextIntoLoadedPlugin()
    {
        var pluginRoot = CreatePluginRoot();
        AddTestPluginsPackage(pluginRoot);
        var logService = new TestLogService();
        var configService = new TestConfigService();
        var pluginContext = new PluginContext(logService, configService);
        pluginContext.SaveConfig("PluginContext.Exercise", "true");
        var manager = new PluginManager(
            logService,
            pluginRoot,
            pluginContext);

        try
        {
            manager.LoadPlugins();

            Assert.NotNull(manager.GetPluginById("test.context-injection"));
            Assert.Equal(
                "available",
                pluginContext.GetConfig("PluginContext.TestValue"));
            Assert.Equal(
                "available",
                configService.GetString("PluginContext.TestValue", string.Empty));

            Assert.Contains(
                logService.InfoMessages,
                message => message.Contains(
                    "ContextTestPlugin.Initialize",
                    StringComparison.Ordinal));
            Assert.Contains(
                logService.InfoMessages,
                message => message.Contains(
                    "ContextTestPlugin.Value=available",
                    StringComparison.Ordinal));
        }
        finally
        {
            await manager.StopAllPluginsAsync();
            TryDeleteDirectory(pluginRoot);
        }
    }

    private static string CreatePluginRoot()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "121MES.Next.PluginContextTests",
            Guid.NewGuid().ToString("N"),
            "Plugins");
        Directory.CreateDirectory(root);
        return root;
    }

    private static void AddTestPluginsPackage(string pluginRoot)
    {
        var packageDirectory = Path.Combine(pluginRoot, "TestPlugins");
        Directory.CreateDirectory(packageDirectory);

        var sourceAssemblyPath = Path.Combine(
            AppContext.BaseDirectory,
            "121MES.TestPlugins.dll");
        var targetAssemblyPath = Path.Combine(
            packageDirectory,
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
            Path.Combine(packageDirectory, "plugin.json"),
            """
            {
              "entryAssembly": "121MES.TestPlugins.dll"
            }
            """);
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

    private sealed class TestLogService : ILogService
    {
        private readonly object _syncRoot = new();
        private readonly List<string> _infoMessages = [];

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

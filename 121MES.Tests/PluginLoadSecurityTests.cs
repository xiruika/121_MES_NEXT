using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Mes121.App.Services;
using Mes121.Contracts;
using Mes121.Contracts.Logging;
using Xunit;

namespace Mes121.Tests;

public sealed class PluginLoadSecurityTests
{
    [Fact]
    public void NormalPlugin_LoadsFromExplicitEntryAssembly()
    {
        var root = CreatePluginRoot();
        var packageDirectory = AddPluginPackage(
            root,
            "Normal",
            "121MES.TestPlugins.dll");
        var log = new TestLogService();
        var manager = new PluginManager(log, root);

        try
        {
            manager.LoadPlugins();

            Assert.NotNull(manager.GetPluginById("test.running-a"));
            Assert.Equal(
                1,
                log.InfoMessages.Count(
                    message => message.Contains(
                        Path.Combine(packageDirectory, "121MES.TestPlugins.dll"),
                        StringComparison.OrdinalIgnoreCase)));

            var plugin = Assert.IsAssignableFrom<IPlugin>(
                manager.GetPluginById("test.running-a"));
            var implementationContract = plugin.GetType()
                .GetInterfaces()
                .Single(type => type.FullName == typeof(IPlugin).FullName);

            Assert.Same(typeof(IPlugin), implementationContract);
            Assert.Same(typeof(IPlugin).Assembly, implementationContract.Assembly);
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void ContractsCopyInPluginPackage_IsIgnoredInFavorOfHostInstance()
    {
        var root = CreatePluginRoot();
        AddPluginPackage(
            root,
            "Sample",
            "121MES.SamplePlugin.dll",
            "CommunityToolkit.Mvvm.dll",
            "121MES.Contracts.dll");
        var log = new TestLogService();
        var manager = new PluginManager(log, root);

        try
        {
            manager.LoadPlugins();

            var plugin = manager.GetPluginById("sample.plugin");
            Assert.True(
                plugin is not null,
                string.Join(Environment.NewLine, log.ErrorMessages));
            var implementationContract = plugin!.GetType()
                .GetInterfaces()
                .Single(type => type.FullName == typeof(IPlugin).FullName);

            Assert.Same(typeof(IPlugin), implementationContract);
            Assert.Same(typeof(IPlugin).Assembly, implementationContract.Assembly);
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void IncompatibleContractsVersion_IsRejectedExplicitly()
    {
        var loadContextType = typeof(PluginManager).Assembly.GetType(
            "Mes121.App.Services.PluginLoadContext",
            throwOnError: true)!;
        var loadContext = Activator.CreateInstance(
            loadContextType,
            [
                "IncompatibleContracts",
                Path.Combine(
                    AppContext.BaseDirectory,
                    "121MES.TestPlugins.dll")
            ])!;
        Assert.False(Assert.IsAssignableFrom<AssemblyLoadContext>(loadContext).IsCollectible);
        var loadMethod = loadContextType.GetMethod(
            "Load",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("未找到 PluginLoadContext.Load。");
        var incompatibleContractsName = new AssemblyName(
            typeof(IPlugin).Assembly.GetName().Name!)
        {
            Version = new Version(999, 0, 0, 0)
        };

        var exception = Assert.Throws<TargetInvocationException>(
            () => loadMethod.Invoke(
                loadContext,
                [incompatibleContractsName]));

        Assert.NotNull(exception.InnerException);
        Assert.Contains(
            "Contracts 程序集与宿主不兼容",
            exception.InnerException.Message,
            StringComparison.Ordinal);
        Assert.Contains(
            "999.0.0.0",
            exception.InnerException.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void DuplicatePluginIdAndDirectory_AreRejectedExplicitly()
    {
        var root = CreatePluginRoot();
        AddPluginPackage(root, "Normal", "121MES.TestPlugins.dll");
        var log = new TestLogService();
        var manager = new PluginManager(log, root);

        try
        {
            manager.LoadPlugins();
            var firstCount = manager.GetAllPlugins().Count;

            Assert.Single(
                manager.GetAllPlugins(),
                plugin => plugin.Id == "test.duplicate");
            Assert.Contains(
                log.ErrorMessages,
                error => error.Contains("重复插件 Id", StringComparison.Ordinal));

            manager.LoadPlugins();

            Assert.Equal(firstCount, manager.GetAllPlugins().Count);
            Assert.Contains(
                log.ErrorMessages,
                error => error.Contains("重复插件目录", StringComparison.Ordinal));
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void DuplicateEntryAssemblyInTwoDirectories_IsRejected()
    {
        var root = CreatePluginRoot();
        AddPluginPackage(root, "A", "121MES.TestPlugins.dll");
        AddPluginPackage(root, "B", "121MES.TestPlugins.dll");
        var log = new TestLogService();
        var manager = new PluginManager(log, root);

        try
        {
            manager.LoadPlugins();

            Assert.Equal(
                1,
                manager.GetAllPlugins().Count(
                    plugin => plugin.Id == "test.running-a"));
            Assert.Contains(
                log.ErrorMessages,
                error => error.Contains("入口程序集重复", StringComparison.Ordinal));
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void DependencyDll_IsNotTreatedAsPluginEntry()
    {
        var root = CreatePluginRoot();
        var packageDirectory = AddPluginPackage(
            root,
            "WithDependency",
            "121MES.TestPlugins.dll",
            "CommunityToolkit.Mvvm.dll");
        var log = new TestLogService();
        var manager = new PluginManager(log, root);

        try
        {
            manager.LoadPlugins();

            Assert.NotNull(manager.GetPluginById("test.running-a"));
            Assert.DoesNotContain(
                log.InfoMessages,
                message => message.Contains(
                    Path.Combine(packageDirectory, "CommunityToolkit.Mvvm.dll"),
                    StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void MissingDependency_ReportsAssemblyPluginEntryAndPhase()
    {
        var root = CreatePluginRoot();
        var packageDirectory = AddPluginPackage(
            root,
            "MissingDependency",
            "121MES.DependencyTestPlugin.dll");
        var log = new TestLogService();
        var manager = new PluginManager(log, root);

        try
        {
            manager.LoadPlugins();

            Assert.Null(manager.GetPluginById("test.dependency"));
            Assert.True(
                log.ErrorMessages.Any(
                    error => error.Contains(
                            "121MES.TestPluginDependency",
                            StringComparison.Ordinal)
                        && error.Contains("MissingDependency", StringComparison.Ordinal)
                        && error.Contains(
                            "121MES.DependencyTestPlugin.dll",
                            StringComparison.Ordinal)
                        && error.Contains("读取插件类型", StringComparison.Ordinal)),
                string.Join(Environment.NewLine, log.ErrorMessages));
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void OneBrokenPackage_DoesNotPreventOtherPackagesFromLoading()
    {
        var root = CreatePluginRoot();
        AddPluginPackage(
            root,
            "A-Broken",
            "121MES.DependencyTestPlugin.dll");
        AddPluginPackage(
            root,
            "B-Good",
            "121MES.TestPlugins.dll");
        var log = new TestLogService();
        var manager = new PluginManager(log, root);

        try
        {
            manager.LoadPlugins();

            Assert.Null(manager.GetPluginById("test.dependency"));
            Assert.NotNull(manager.GetPluginById("test.running-a"));
            Assert.True(
                log.ErrorMessages.Any(
                    error => error.Contains(
                        "121MES.TestPluginDependency",
                        StringComparison.Ordinal)),
                string.Join(Environment.NewLine, log.ErrorMessages));
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void SamePluginInstance_CannotBeRegisteredTwice()
    {
        var root = CreatePluginRoot();
        AddPluginPackage(root, "Normal", "121MES.TestPlugins.dll");
        var log = new TestLogService();
        var manager = new PluginManager(log, root);

        try
        {
            manager.LoadPlugins();
            var plugin = Assert.IsAssignableFrom<IPlugin>(
                manager.GetPluginById("test.running-a"));

            Assert.False(manager.AddPlugin(plugin));
            Assert.Contains(
                log.ErrorMessages,
                error => error.Contains("插件实例重复", StringComparison.Ordinal));
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    private static string CreatePluginRoot()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "121MES.Next.PluginLoadSecurityTests",
            Guid.NewGuid().ToString("N"),
            "Plugins");
        Directory.CreateDirectory(root);
        return root;
    }

    private static string AddPluginPackage(
        string pluginRoot,
        string packageName,
        string entryAssemblyFileName,
        params string[] dependencyFileNames)
    {
        var packageDirectory = Path.Combine(pluginRoot, packageName);
        Directory.CreateDirectory(packageDirectory);

        var sourceAssemblyPath = Path.Combine(
            AppContext.BaseDirectory,
            entryAssemblyFileName);
        var targetAssemblyPath = Path.Combine(
            packageDirectory,
            entryAssemblyFileName);
        File.Copy(sourceAssemblyPath, targetAssemblyPath);

        var sourceDepsPath = Path.ChangeExtension(sourceAssemblyPath, ".deps.json");
        if (File.Exists(sourceDepsPath))
        {
            File.Copy(
                sourceDepsPath,
                Path.ChangeExtension(targetAssemblyPath, ".deps.json"));
        }

        foreach (var dependencyFileName in dependencyFileNames)
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, dependencyFileName),
                Path.Combine(packageDirectory, dependencyFileName));
        }

        File.WriteAllText(
            Path.Combine(packageDirectory, "plugin.json"),
            $$"""
            {
              "entryAssembly": "{{entryAssemblyFileName}}"
            }
            """);

        return packageDirectory;
    }

    private static void TryDeleteDirectory(string pluginRoot)
    {
        try
        {
            Directory.Delete(pluginRoot, recursive: true);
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
        private readonly List<string> _errorMessages = [];
        private readonly List<string> _infoMessages = [];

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
                _errorMessages.Add(message);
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

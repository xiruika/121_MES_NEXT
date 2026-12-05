using System.IO;
using Mes121.App.Services.Plugins;
using Xunit;

namespace Mes121.Tests;

public sealed class PluginDiscoveryServiceTests
{
    [Fact]
    public void ResolveDefaultPluginsDirectory_PrefersRuntimePluginsDirectory()
    {
        var testRoot = CreateTestRoot();

        try
        {
            var appProjectDirectory = Path.Combine(testRoot, "121MES.App");
            var appBaseDirectory = Path.Combine(
                appProjectDirectory,
                "bin",
                "Debug",
                "net10.0-windows");
            var runtimePluginsDirectory = Path.Combine(
                appBaseDirectory,
                "Plugins");
            var projectPluginsDirectory = Path.Combine(
                appProjectDirectory,
                "Plugins");

            Directory.CreateDirectory(runtimePluginsDirectory);
            Directory.CreateDirectory(projectPluginsDirectory);
            File.WriteAllText(
                Path.Combine(appProjectDirectory, "121MES.App.csproj"),
                "<Project />");

            var resolvedDirectory =
                PluginDiscoveryService.ResolveDefaultPluginsDirectory(
                    appBaseDirectory);

            Assert.Equal(
                Path.GetFullPath(runtimePluginsDirectory),
                resolvedDirectory);
        }
        finally
        {
            TryDeleteDirectory(testRoot);
        }
    }

    [Fact]
    public void ResolveDefaultPluginsDirectory_UsesAppProjectPluginsWhenRuntimeOutputIsMissing()
    {
        var testRoot = CreateTestRoot();

        try
        {
            var appProjectDirectory = Path.Combine(testRoot, "121MES.App");
            var appBaseDirectory = Path.Combine(
                appProjectDirectory,
                "bin",
                "Release",
                "net10.0-windows");
            var projectPluginsDirectory = Path.Combine(
                appProjectDirectory,
                "Plugins");

            Directory.CreateDirectory(appBaseDirectory);
            Directory.CreateDirectory(projectPluginsDirectory);
            File.WriteAllText(
                Path.Combine(appProjectDirectory, "121MES.App.csproj"),
                "<Project />");

            var resolvedDirectory =
                PluginDiscoveryService.ResolveDefaultPluginsDirectory(
                    appBaseDirectory);

            Assert.Equal(
                Path.GetFullPath(projectPluginsDirectory),
                resolvedDirectory);
        }
        finally
        {
            TryDeleteDirectory(testRoot);
        }
    }

    [Fact]
    public void ResolveDefaultPluginsDirectory_FallsBackToRuntimePathWithoutProjectLayout()
    {
        var testRoot = CreateTestRoot();

        try
        {
            var appBaseDirectory = Path.Combine(
                testRoot,
                "published",
                "net10.0-windows");
            Directory.CreateDirectory(appBaseDirectory);

            var resolvedDirectory =
                PluginDiscoveryService.ResolveDefaultPluginsDirectory(
                    appBaseDirectory);

            Assert.Equal(
                Path.GetFullPath(
                    Path.Combine(appBaseDirectory, "Plugins")),
                resolvedDirectory);
        }
        finally
        {
            TryDeleteDirectory(testRoot);
        }
    }

    private static string CreateTestRoot()
    {
        var testRoot = Path.Combine(
            Path.GetTempPath(),
            "121MES.Next.PluginDiscoveryServiceTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testRoot);
        return testRoot;
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception)
        {
            // 测试清理失败不应覆盖断言结果。
        }
    }
}

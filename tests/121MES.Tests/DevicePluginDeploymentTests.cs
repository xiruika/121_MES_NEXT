using System.IO;
using System.Text.Json;
using Mes121.App.Services;
using Mes121.App.Services.Plugins;
using Mes121.Contracts;
using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class DevicePluginDeploymentTests
{
    [Theory]
    [InlineData(
        "PlcPlugin",
        "121MES.PlcPlugin.dll",
        "PLC.dll")]
    [InlineData(
        "SocketPlugin",
        "121MES.SocketPlugin.dll",
        "MYSocket.dll")]
    public void DeployedPackage_ContainsManifestEntryAndPrivateDependencies(
        string packageName,
        string entryAssembly,
        string dependencyAssembly)
    {
        var packageDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Plugins",
            packageName);

        Assert.True(Directory.Exists(packageDirectory));
        Assert.True(File.Exists(Path.Combine(
            packageDirectory,
            entryAssembly)));
        Assert.True(File.Exists(Path.Combine(
            packageDirectory,
            Path.ChangeExtension(entryAssembly, ".deps.json"))));
        Assert.True(File.Exists(Path.Combine(
            packageDirectory,
            dependencyAssembly)));

        using var manifest = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(packageDirectory, "plugin.json")));
        Assert.Equal(
            entryAssembly,
            manifest.RootElement.GetProperty("entryAssembly").GetString());
    }

    [Fact]
    public async Task PlcAndSocketPlugins_LoadAndStartInIndependentContexts()
    {
        var sourceRoot = Path.Combine(
            AppContext.BaseDirectory,
            "Plugins");
        var temporaryRoot = Directory.CreateTempSubdirectory(
            "121MES.DevicePlugins.");

        try
        {
            CopyPackage(sourceRoot, temporaryRoot.FullName, "PlcPlugin");
            CopyPackage(sourceRoot, temporaryRoot.FullName, "SocketPlugin");

            var plcConfigurationJson = PlcConfigurationJson.Serialize(
                new PlcPluginOptions
                {
                    IsEnabled = false
                });
            var manager = new PluginManager(
                new RecordingLogService(),
                temporaryRoot.FullName,
                new RecordingDevicePluginContext(
                    configurationValues: new Dictionary<string, string>
                    {
                        [PlcConfigurationService.ConfigurationKey] =
                            plcConfigurationJson
                    }));
            manager.LoadPlugins();

            var plcPlugin = manager.GetPluginById("device.plc");
            var socketPlugin = manager.GetPluginById("device.socket");

            Assert.NotNull(plcPlugin);
            Assert.NotNull(socketPlugin);
            Assert.NotEqual(
                plcPlugin.GetType().Assembly.GetName().Name,
                socketPlugin.GetType().Assembly.GetName().Name);

            Assert.True(await manager.StartPluginAsync(plcPlugin.Id));
            Assert.True(await manager.StartPluginAsync(socketPlugin.Id));
            Assert.Equal(PluginStatus.Running, manager.GetPluginStatus(plcPlugin.Id));
            Assert.Equal(PluginStatus.Running, manager.GetPluginStatus(socketPlugin.Id));

            await manager.StopAllPluginsAsync();
            Assert.Equal(PluginStatus.Stopped, manager.GetPluginStatus(plcPlugin.Id));
            Assert.Equal(PluginStatus.Stopped, manager.GetPluginStatus(socketPlugin.Id));
        }
        finally
        {
            try
            {
                temporaryRoot.Delete(recursive: true);
            }
            catch
            {
                // 非收集式加载上下文可能暂时保留临时 DLL 的文件句柄。
            }
        }
    }

    private static void CopyPackage(
        string sourceRoot,
        string destinationRoot,
        string packageName)
    {
        var sourceDirectory = Path.Combine(sourceRoot, packageName);
        var destinationDirectory = Path.Combine(destinationRoot, packageName);
        Directory.CreateDirectory(destinationDirectory);

        foreach (var sourceFile in Directory.EnumerateFiles(sourceDirectory))
        {
            File.Copy(
                sourceFile,
                Path.Combine(
                    destinationDirectory,
                    Path.GetFileName(sourceFile)));
        }
    }
}

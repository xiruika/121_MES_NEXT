using Mes121.App.Services.Plugins;
using Mes121.Contracts;
using Mes121.Contracts.Logging;
using Xunit;
using DevicePluginType = Mes121.DevicePlugin.DevicePlugin;

namespace Mes121.Tests;

public sealed class DevicePluginTests
{
    [Fact]
    public void DevicePlugin_HasExpectedMetadataAndAutoStarts()
    {
        var plugin = new DevicePluginType();

        Assert.Equal("device.plugin", plugin.Id);
        Assert.Equal("设备通讯插件", plugin.Name);
        Assert.True(plugin.AutoStart);
        Assert.Null(((IPlugin)plugin).CreateView());
    }

    [Fact]
    public async Task DevicePlugin_CanBeStartedAndStoppedThroughHostLifecycle()
    {
        var plugin = new DevicePluginType();
        var manager = new PluginManager(new TestLogService());

        Assert.True(manager.AddPlugin(plugin));

        Assert.True(await manager.StartPluginAsync(plugin.Id));
        Assert.Equal(PluginStatus.Running, manager.GetPluginStatus(plugin.Id));

        Assert.True(await manager.StartPluginAsync(plugin.Id));
        Assert.Equal(PluginStatus.Running, manager.GetPluginStatus(plugin.Id));

        Assert.True(await manager.StopPluginAsync(plugin.Id));
        Assert.Equal(PluginStatus.Stopped, manager.GetPluginStatus(plugin.Id));

        Assert.True(await manager.StopPluginAsync(plugin.Id));
        Assert.Equal(PluginStatus.Stopped, manager.GetPluginStatus(plugin.Id));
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
}

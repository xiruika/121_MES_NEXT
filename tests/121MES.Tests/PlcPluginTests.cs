using Mes121.App.Services;
using Mes121.App.Services.Plugins;
using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class PlcPluginTests
{
    [Fact]
    public void PlcPlugin_HasIndependentMetadataAndAutoStarts()
    {
        var plugin = new PlcPlugin();

        Assert.Equal("device.plc", plugin.Id);
        Assert.Equal("PLC 通讯插件", plugin.Name);
        Assert.True(plugin.AutoStart);
        Assert.Null(((Mes121.Contracts.IPlugin)plugin).CreateView());
    }

    [Fact]
    public async Task PlcPlugin_HostLifecycleIsIdempotentWithoutPorts()
    {
        var plugin = new PlcPlugin();
        var context = new RecordingDevicePluginContext();
        plugin.Initialize(context);

        await plugin.StartAsync(CancellationToken.None);
        await plugin.StartAsync(CancellationToken.None);
        await plugin.StopAsync();
        await plugin.StopAsync();

        Assert.NotNull(plugin.PortManager);
        Assert.Empty(plugin.PortManager.GetStates());
        Assert.Contains(
            context.InfoMessages,
            message => message.Contains(
                "未注册 PLC 端口",
                StringComparison.Ordinal));
        Assert.Empty(context.ErrorMessages);
    }

    [Fact]
    public async Task PlcPlugin_CanBeManagedByHost()
    {
        var plugin = new PlcPlugin();
        var manager = new PluginManager(new RecordingLogService());

        Assert.True(manager.AddPlugin(plugin));
        Assert.True(await manager.StartPluginAsync(plugin.Id));
        Assert.Equal(PluginStatus.Running, manager.GetPluginStatus(plugin.Id));
        Assert.True(await manager.StopPluginAsync(plugin.Id));
        Assert.Equal(PluginStatus.Stopped, manager.GetPluginStatus(plugin.Id));
    }

    [Fact]
    public void PlcPlugin_RepeatedInitializeReusesPortManager()
    {
        var plugin = new PlcPlugin();

        plugin.Initialize(new RecordingDevicePluginContext());
        var portManager = plugin.PortManager;

        plugin.Initialize(new RecordingDevicePluginContext());

        Assert.NotNull(portManager);
        Assert.Same(portManager, plugin.PortManager);
    }
}

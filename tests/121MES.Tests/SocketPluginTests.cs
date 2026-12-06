using System.Net;
using System.Net.Sockets;
using Mes121.App.Services;
using Mes121.App.Services.Plugins;
using Mes121.DevicePlugin.Socket;
using Xunit;

namespace Mes121.Tests;

[Collection("LegacySocketCompatibility")]
public sealed class SocketPluginTests
{
    [Fact]
    public void SocketServerOptions_UnsafeSerializationIsDisabledByDefault()
    {
        var options = new SocketServerOptions();

        Assert.False(
            options.EnableUnsafeBinaryFormatterSerialization);
    }

    [Fact]
    public void SocketPlugin_HasIndependentMetadataAndAutoStarts()
    {
        var plugin = new SocketPlugin();

        Assert.Equal("device.socket", plugin.Id);
        Assert.Equal("Socket 通讯插件", plugin.Name);
        Assert.True(plugin.AutoStart);
        Assert.Null(((Mes121.Contracts.IPlugin)plugin).CreateView());
    }

    [Fact]
    public async Task SocketPlugin_HostLifecycleIsIdempotent()
    {
        var plugin = new SocketPlugin();
        var manager = new PluginManager(new RecordingLogService());

        Assert.True(manager.AddPlugin(plugin));
        Assert.True(await manager.StartPluginAsync(plugin.Id));
        Assert.Equal(PluginStatus.Running, manager.GetPluginStatus(plugin.Id));
        Assert.True(await manager.StartPluginAsync(plugin.Id));
        Assert.True(await manager.StopPluginAsync(plugin.Id));
        Assert.Equal(PluginStatus.Stopped, manager.GetPluginStatus(plugin.Id));
        Assert.True(await manager.StopPluginAsync(plugin.Id));
    }

    [Fact]
    public void SocketPlugin_RepeatedInitializeReusesSocketService()
    {
        var plugin = new SocketPlugin();

        plugin.Initialize(new RecordingDevicePluginContext());
        var service = plugin.SocketServerService;

        plugin.Initialize(new RecordingDevicePluginContext());

        Assert.NotNull(service);
        Assert.Same(service, plugin.SocketServerService);
    }

    [Fact]
    public async Task SocketPlugin_StartSocketAndStopLifecycleAreIndependent()
    {
        var plugin = new SocketPlugin();
        var context = new RecordingDevicePluginContext();
        plugin.Initialize(context);

        Assert.True(await plugin.StartSocketServerAsync(
            CreateOptions(GetAvailablePort()),
            CancellationToken.None));
        Assert.True(plugin.SocketServerService?.IsRunning);

        await plugin.StartAsync(CancellationToken.None);
        await plugin.StopAsync();

        Assert.False(plugin.SocketServerService?.IsRunning);
        Assert.DoesNotContain(
            context.ErrorMessages,
            message => message.Contains(
                "Socket 服务端停止失败",
                StringComparison.Ordinal));
    }

    [Fact]
    public async Task SocketPlugin_StopFailureIsReportedToHostContext()
    {
        var plugin = new SocketPlugin();
        var context = new RecordingDevicePluginContext();
        plugin.Initialize(context);
        await plugin.SocketServerService!.DisposeAsync();

        var exception = await Assert.ThrowsAsync<AggregateException>(
            () => plugin.StopAsync());

        Assert.Single(exception.InnerExceptions);
        Assert.Contains(
            context.ErrorMessages,
            message => message.Contains(
                "Socket 服务端停止失败",
                StringComparison.Ordinal));
    }

    [Fact]
    public async Task
        SocketPlugin_StartWithoutExplicitCompatibility_Rejects()
    {
        var switchWasEnabled =
            LegacyBinaryFormatterCompatibility.IsEnabled;
        var plugin = new SocketPlugin();
        var context = new RecordingDevicePluginContext();
        plugin.Initialize(context);

        Assert.False(await plugin.StartSocketServerAsync(
            CreateOptions(
                GetAvailablePort(),
                enableUnsafeBinaryFormatterSerialization: false),
            CancellationToken.None));

        Assert.False(plugin.SocketServerService?.IsRunning);
        Assert.Equal(
            switchWasEnabled,
            LegacyBinaryFormatterCompatibility.IsEnabled);
        Assert.Contains(
            context.ErrorMessages,
            message => message.Contains(
                "BinaryFormatter",
                StringComparison.Ordinal));
    }

    private static SocketServerOptions CreateOptions(
        int port,
        bool enableUnsafeBinaryFormatterSerialization = true)
        => new()
        {
            ListenIp = "127.0.0.1",
            Port = port,
            MaxClientNum = 10,
            ClientStatePollInterval = TimeSpan.FromMilliseconds(20),
            EnableUnsafeBinaryFormatterSerialization =
                enableUnsafeBinaryFormatterSerialization
        };

    private static int GetAvailablePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();

        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }
}

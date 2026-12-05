using System.Net;
using System.Net.Sockets;
using Mes121.App.Services;
using Mes121.App.Services.Plugins;
using Mes121.Contracts;
using Mes121.Contracts.Logging;
using Mes121.DevicePlugin.Socket;
using Xunit;
using DevicePluginType = Mes121.DevicePlugin.DevicePlugin;

namespace Mes121.Tests;

[Collection("LegacySocketCompatibility")]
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

    [Fact]
    public async Task DevicePlugin_RepeatedLifecycleWithoutPorts_IsIdempotent()
    {
        var plugin = new DevicePluginType();
        var context = new RecordingPluginContext();
        plugin.Initialize(context);

        await plugin.StartAsync(CancellationToken.None);
        await plugin.StartAsync(CancellationToken.None);
        await plugin.StopAsync();
        await plugin.StopAsync();

        Assert.NotNull(plugin.PortManager);
        Assert.Empty(plugin.PortManager.GetStates());
        Assert.NotNull(plugin.SocketServerService);
        Assert.False(plugin.SocketServerService.IsRunning);
        Assert.Contains(
            context.InfoMessages,
            message => message.Contains(
                "未注册 PLC 端口",
                StringComparison.Ordinal));
        Assert.DoesNotContain(
            context.InfoMessages,
            message => message.Contains(
                "PLC 连接底座就绪",
                StringComparison.Ordinal));
        Assert.Empty(context.ErrorMessages);
    }

    [Fact]
    public void DevicePlugin_RepeatedInitialize_ReusesExistingServices()
    {
        var plugin = new DevicePluginType();
        var firstContext = new RecordingPluginContext();
        var secondContext = new RecordingPluginContext();

        plugin.Initialize(firstContext);
        var portManager = plugin.PortManager;
        var socketServerService = plugin.SocketServerService;

        plugin.Initialize(secondContext);

        Assert.Same(portManager, plugin.PortManager);
        Assert.Same(socketServerService, plugin.SocketServerService);
        Assert.Empty(plugin.PortManager!.GetStates());
        Assert.False(plugin.SocketServerService!.IsRunning);
    }

    [Fact]
    public async Task DevicePlugin_StartFailure_DoesNotStopIndependentSocket()
    {
        var plugin = new DevicePluginType();
        using var startupCancellation = new CancellationTokenSource();
        var context = new RecordingPluginContext(
            onInfo: message =>
            {
                if (message.Contains(
                        "未注册 PLC 端口",
                        StringComparison.Ordinal))
                {
                    startupCancellation.Cancel();
                }
            });
        plugin.Initialize(context);
        var port = GetAvailablePort();

        Assert.True(await plugin.StartSocketServerAsync(
            CreateSocketOptions(port),
            CancellationToken.None));
        Assert.True(plugin.SocketServerService?.IsRunning);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => plugin.StartAsync(startupCancellation.Token));

        Assert.True(plugin.SocketServerService?.IsRunning);
        await plugin.StopAsync();
        Assert.False(plugin.SocketServerService?.IsRunning);
    }

    [Fact]
    public async Task DevicePlugin_StopFailures_AreBothLogged()
    {
        var plugin = new DevicePluginType();
        var context = new RecordingPluginContext();
        plugin.Initialize(context);

        await plugin.PortManager!.DisposeAsync();
        await plugin.SocketServerService!.DisposeAsync();

        var exception = await Assert.ThrowsAsync<AggregateException>(
            () => plugin.StopAsync());

        Assert.Equal(2, exception.InnerExceptions.Count);
        Assert.Contains(
            context.ErrorMessages,
            message => message.Contains(
                "PLC 端口管理器停止失败",
                StringComparison.Ordinal));
        Assert.Contains(
            context.ErrorMessages,
            message => message.Contains(
                "Socket 服务端停止失败",
                StringComparison.Ordinal));
    }

    private static SocketServerOptions CreateSocketOptions(int port)
        => new()
        {
            ListenIp = "127.0.0.1",
            Port = port,
            MaxClientNum = 10,
            ClientStatePollInterval = TimeSpan.FromMilliseconds(20)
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

    private sealed class RecordingPluginContext(
        Action<string>? onInfo = null) : IPluginContext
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

        public void LogInfo(string message)
        {
            lock (_syncRoot)
            {
                _infoMessages.Add(message);
            }

            onInfo?.Invoke(message);
        }

        public void LogError(string message, Exception? exception = null)
        {
            lock (_syncRoot)
            {
                _errorMessages.Add(
                    exception is null
                        ? message
                        : $"{message} | {exception.Message}");
            }
        }

        public string? GetConfig(string key) => null;

        public void SaveConfig(string key, string value)
        {
        }
    }
}

using Mes121.App.Services;
using Mes121.App.Services.Plugins;
using Mes121.DevicePlugin.Plc;
using PLC;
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
    public async Task PlcPlugin_HostLifecycle_StartsOneRunWithThirtyEightUnits()
    {
        var clientFactory = CreateSuccessfulPlcClientFactory();
        var plugin = new PlcPlugin(clientFactory);
        var context = CreateConfiguredContext();
        plugin.Initialize(context);

        await plugin.StartAsync(CancellationToken.None);
        var portManager = Assert.IsType<PlcPortManager>(
            plugin.PortManager);
        var configuration = Assert.IsType<PlcPluginOptions>(
            plugin.Configuration);
        var signalPort = portManager.GetPort(
            configuration.SignalPort!.PortOptions.Name);
        var mesPort = portManager.GetPort(
            configuration.MesPort!.PortOptions.Name);

        Assert.Equal(2, portManager.GetStates().Count);
        Assert.Equal(30, signalPort.CommunicationUnits.Count);
        Assert.Equal(8, mesPort.CommunicationUnits.Count);
        Assert.Equal(
            38,
            signalPort.CommunicationUnits.Count
                + mesPort.CommunicationUnits.Count);
        Assert.Equal(2, portManager.ActivePollingTaskCount);
        Assert.Equal(2, clientFactory.CreatedClients.Count);
        Assert.Equal(
            [
                configuration.SignalPort.PortOptions.Name,
                configuration.MesPort.PortOptions.Name
            ],
            clientFactory.CreatedPortNames);

        await plugin.StartAsync(CancellationToken.None);

        Assert.Same(portManager, plugin.PortManager);
        Assert.Equal(2, portManager.ActivePollingTaskCount);
        Assert.Equal(2, clientFactory.CreatedClients.Count);

        await plugin.StopAsync();
        await plugin.StopAsync();

        Assert.Null(plugin.PortManager);
        Assert.All(
            clientFactory.CreatedClients,
            client => Assert.Equal(1, client.DisposeCount));
        Assert.Contains(
            context.InfoMessages,
            message => message.Contains(
                "Signal 和 MES 运行端口装配完成",
                StringComparison.Ordinal));
        Assert.Empty(context.ErrorMessages);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task PlcPlugin_Start_AllowsIndependentInitialConnectionResults(
        bool signalConnects,
        bool mesConnects)
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration();
        FakePlcClient? signalClient = null;
        FakePlcClient? mesClient = null;
        var clientFactory = new FakePlcClientFactory
        {
            ClientFactoryByPortName = portName =>
            {
                var isSignalPort = string.Equals(
                    portName,
                    configuration.SignalPort!.PortOptions.Name,
                    StringComparison.Ordinal);
                var shouldConnect = isSignalPort
                        ? signalConnects
                        : mesConnects;
                var client = new FakePlcClient
                {
                    ReadHandler = static (_, _) =>
                        Task.FromResult(
                            new PlcReadResult(true, [0])),
                    WriteHandler = static (_, _, _) =>
                        Task.FromResult(true)
                };
                client.ConnectHandler = _ =>
                {
                    client.IsConnected = shouldConnect;
                    return Task.FromResult(shouldConnect);
                };
                client.ReconnectHandler = _ =>
                {
                    client.IsConnected = shouldConnect;
                    return Task.FromResult(shouldConnect);
                };
                if (isSignalPort)
                {
                    signalClient = client;
                }
                else
                {
                    mesClient = client;
                }

                return client;
            }
        };
        var plugin = new PlcPlugin(clientFactory);
        plugin.Initialize(CreateConfiguredContext(configuration));

        await plugin.StartAsync(CancellationToken.None);

        var portManager = Assert.IsType<PlcPortManager>(
            plugin.PortManager);
        var signalPort = portManager.GetPort(
            configuration.SignalPort!.PortOptions.Name);
        var mesPort = portManager.GetPort(
            configuration.MesPort!.PortOptions.Name);
        Assert.NotNull(signalClient);
        Assert.NotNull(mesClient);
        Assert.Equal(2, portManager.ActivePollingTaskCount);
        await WaitUntilAsync(
            () => signalConnects
                || (signalClient.ReconnectCount >= 1
                    && signalPort.State
                        == PlcConnectionState.Disconnected));
        await WaitUntilAsync(
            () => mesConnects
                || (mesClient.ReconnectCount >= 1
                    && mesPort.State
                        == PlcConnectionState.Disconnected));
        Assert.Equal(
            signalConnects
                ? PlcConnectionState.Connected
                : PlcConnectionState.Disconnected,
            signalPort.State);
        Assert.Equal(
            mesConnects
                ? PlcConnectionState.Connected
                : PlcConnectionState.Disconnected,
            mesPort.State);
        if (signalConnects)
        {
            await WaitUntilAsync(
                () => signalPort.ExecuteSuccessCount > 0);
        }

        if (mesConnects)
        {
            await WaitUntilAsync(
                () => mesPort.ExecuteSuccessCount > 0);
        }

        await plugin.StopAsync();

        Assert.Null(plugin.PortManager);
        Assert.Equal(0, portManager.ActivePollingTaskCount);
        Assert.All(
            clientFactory.CreatedClients,
            client => Assert.Equal(1, client.DisposeCount));
    }

    [Fact]
    public async Task PlcPlugin_CanBeManagedByHost()
    {
        var plugin = new PlcPlugin(
            CreateSuccessfulPlcClientFactory());
        plugin.Initialize(CreateConfiguredContext());
        var manager = new PluginManager(new RecordingLogService());

        Assert.True(manager.AddPlugin(plugin));
        Assert.True(await manager.StartPluginAsync(plugin.Id));
        Assert.Equal(PluginStatus.Running, manager.GetPluginStatus(plugin.Id));
        Assert.True(await manager.StopPluginAsync(plugin.Id));
        Assert.Equal(PluginStatus.Stopped, manager.GetPluginStatus(plugin.Id));
    }

    [Fact]
    public async Task HostLifecycle_StopThenStart_CreatesNewClientsAndRuntime()
    {
        var clientFactory = CreateSuccessfulPlcClientFactory();
        var plugin = new PlcPlugin(clientFactory);
        plugin.Initialize(CreateConfiguredContext());
        var manager = new PluginManager(new RecordingLogService());
        Assert.True(manager.AddPlugin(plugin));

        Assert.True(await manager.StartPluginAsync(plugin.Id));
        var firstPortManager = Assert.IsType<PlcPortManager>(
            plugin.PortManager);
        var firstClients = clientFactory.CreatedClients.ToArray();
        Assert.Equal(2, firstClients.Length);
        Assert.Equal(2, firstPortManager.ActivePollingTaskCount);

        Assert.True(await manager.StopPluginAsync(plugin.Id));

        Assert.Null(plugin.PortManager);
        Assert.Equal(0, firstPortManager.ActivePollingTaskCount);
        Assert.All(
            firstClients,
            client =>
            {
                Assert.Equal(1, client.DisposeCount);
                Assert.Equal(0, client.MessageSubscriberCount);
            });

        Assert.True(await manager.StartPluginAsync(plugin.Id));

        var secondPortManager = Assert.IsType<PlcPortManager>(
            plugin.PortManager);
        var allClients = clientFactory.CreatedClients.ToArray();
        Assert.NotSame(firstPortManager, secondPortManager);
        Assert.Equal(4, allClients.Length);
        Assert.Equal(2, secondPortManager.ActivePollingTaskCount);
        Assert.All(
            allClients.Skip(2),
            client => Assert.DoesNotContain(
                client,
                firstClients));

        Assert.True(await manager.StopPluginAsync(plugin.Id));

        Assert.Null(plugin.PortManager);
        Assert.Equal(0, secondPortManager.ActivePollingTaskCount);
        Assert.All(
            allClients,
            client =>
            {
                Assert.Equal(1, client.DisposeCount);
                Assert.Equal(0, client.MessageSubscriberCount);
            });
    }

    [Fact]
    public void PlcPlugin_RepeatedInitializeDefersPortAssembly()
    {
        var plugin = new PlcPlugin();

        plugin.Initialize(new RecordingDevicePluginContext());
        plugin.Initialize(new RecordingDevicePluginContext());

        Assert.Null(plugin.PortManager);
    }

    [Fact]
    public async Task PlcPlugin_StartWithoutConfigurationFaultsExplicitly()
    {
        var plugin = new PlcPlugin();
        plugin.Initialize(new RecordingDevicePluginContext());

        var exception =
            await Assert.ThrowsAsync<PlcConfigurationLoadException>(
                () => plugin.StartAsync(CancellationToken.None));

        Assert.Contains(
            PlcConfigurationService.ConfigurationKey,
            exception.Message);
        Assert.Null(plugin.Configuration);
    }

    [Fact]
    public async Task PlcPlugin_InvalidConfiguration_FailsBeforeCreatingClients()
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration();
        configuration.SignalPort!.ScanSignals.RemoveAt(0);
        var clientFactory = new FakePlcClientFactory();
        var context = CreateConfiguredContext(configuration);
        var plugin = new PlcPlugin(clientFactory);
        plugin.Initialize(context);

        var exception =
            await Assert.ThrowsAsync<PlcConfigurationLoadException>(
                () => plugin.StartAsync(CancellationToken.None));

        Assert.Contains(
            "ScanSignals",
            exception.Message,
            StringComparison.Ordinal);
        Assert.Empty(clientFactory.CreatedClients);
        Assert.Null(plugin.PortManager);
        Assert.Contains(
            context.ErrorMessages,
            message => message.Contains(
                "启动失败",
                StringComparison.Ordinal));
    }

    [Fact]
    public async Task HostStart_WithMissingPlcConfiguration_IsFaulted()
    {
        var plugin = new PlcPlugin();
        plugin.Initialize(new RecordingDevicePluginContext());
        var manager = new PluginManager(new RecordingLogService());
        Assert.True(manager.AddPlugin(plugin));

        var started =
            await manager.StartPluginAsync(plugin.Id);

        Assert.False(started);
        Assert.Equal(
            PluginStatus.Faulted,
            manager.GetPluginStatus(plugin.Id));
        Assert.Contains(
            PlcConfigurationService.ConfigurationKey,
            manager.GetPluginError(plugin.Id));
    }

    [Fact]
    public async Task PlcPlugin_DisabledConfiguration_SkipsPortStart()
    {
        var json = PlcConfigurationJson.Serialize(
            new PlcPluginOptions
            {
                IsEnabled = false
            });
        var context = new RecordingDevicePluginContext(
            configurationValues: new Dictionary<string, string>
            {
                [PlcConfigurationService.ConfigurationKey] = json
            });
        var clientFactory = new FakePlcClientFactory();
        var plugin = new PlcPlugin(clientFactory);
        plugin.Initialize(context);

        await plugin.StartAsync(CancellationToken.None);

        var configuration =
            Assert.IsType<PlcPluginOptions>(
                plugin.Configuration);
        Assert.False(configuration.IsEnabled);
        Assert.Empty(clientFactory.CreatedClients);
        Assert.Null(plugin.PortManager);
        Assert.Contains(
            context.InfoMessages,
            message => message.Contains(
                "配置已禁用",
                StringComparison.Ordinal));
    }

    [Fact]
    public async Task HostStart_WhenMesPortConnectionFails_StartsPlugin()
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration();
        var clientFactory = new FakePlcClientFactory
        {
            ClientFactoryByPortName = portName =>
            {
                var client = new FakePlcClient();
                if (string.Equals(
                    portName,
                    configuration.MesPort!.PortOptions.Name,
                    StringComparison.Ordinal))
                {
                    client.ConnectHandler = static _ =>
                        Task.FromResult(false);
                    client.ReconnectHandler = static _ =>
                        Task.FromResult(false);
                }

                return client;
            }
        };
        var plugin = new PlcPlugin(clientFactory);
        plugin.Initialize(CreateConfiguredContext(configuration));
        var manager = new PluginManager(new RecordingLogService());
        Assert.True(manager.AddPlugin(plugin));

        var started = await manager.StartPluginAsync(plugin.Id);

        Assert.True(started);
        Assert.Equal(
            PluginStatus.Running,
            manager.GetPluginStatus(plugin.Id));
        var portManager = Assert.IsType<PlcPortManager>(
            plugin.PortManager);
        var signalPort = portManager.GetPort(
            configuration.SignalPort!.PortOptions.Name);
        var mesPort = portManager.GetPort(
            configuration.MesPort!.PortOptions.Name);
        await WaitUntilAsync(
            () => mesPort.State
                == PlcConnectionState.Disconnected);
        Assert.Equal(PlcConnectionState.Connected, signalPort.State);
        Assert.Equal(
            PlcConnectionState.Disconnected,
            mesPort.State);
        Assert.Equal(2, portManager.ActivePollingTaskCount);
        Assert.Equal(2, clientFactory.CreatedClients.Count);

        Assert.True(await manager.StopPluginAsync(plugin.Id));
        Assert.Equal(
            PluginStatus.Stopped,
            manager.GetPluginStatus(plugin.Id));
        Assert.Null(plugin.PortManager);
        Assert.Equal(0, portManager.ActivePollingTaskCount);
        Assert.All(
            clientFactory.CreatedClients,
            client =>
            {
                Assert.True(client.DisconnectCount >= 1);
                Assert.Equal(1, client.DisposeCount);
            });
    }

    [Fact]
    public async Task PlcPlugin_StartCancelled_DisposesPartialRuntime()
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration();
        var mesConnectionEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var clientFactory = new FakePlcClientFactory
        {
            ClientFactoryByPortName = portName =>
            {
                var client = new FakePlcClient
                {
                    ReadHandler = static (_, _) =>
                        Task.FromResult(
                            new PlcReadResult(true, [0])),
                    WriteHandler = static (_, _, _) =>
                        Task.FromResult(true)
                };
                if (string.Equals(
                    portName,
                    configuration.MesPort!.PortOptions.Name,
                    StringComparison.Ordinal))
                {
                    client.ConnectHandler =
                        async cancellationToken =>
                        {
                            mesConnectionEntered.TrySetResult();
                            await Task.Delay(
                                    Timeout.InfiniteTimeSpan,
                                    cancellationToken)
                                .ConfigureAwait(false);
                            client.IsConnected = true;
                            return true;
                        };
                }

                return client;
            }
        };
        var plugin = new PlcPlugin(clientFactory);
        plugin.Initialize(CreateConfiguredContext(configuration));
        using var startupCancellation =
            new CancellationTokenSource();

        var startTask = plugin.StartAsync(
            startupCancellation.Token);
        await mesConnectionEntered.Task
            .WaitAsync(TimeSpan.FromSeconds(2));
        await startupCancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => startTask);

        Assert.Null(plugin.PortManager);
        Assert.Equal(2, clientFactory.CreatedClients.Count);
        Assert.All(
            clientFactory.CreatedClients,
            client =>
            {
                Assert.True(client.DisconnectCount >= 1);
                Assert.Equal(1, client.DisposeCount);
                Assert.Equal(0, client.MessageSubscriberCount);
            });
    }

    private static RecordingDevicePluginContext CreateConfiguredContext(
        PlcPluginOptions? configuration = null)
    {
        var json = PlcConfigurationJson.Serialize(
            configuration
                ?? PlcPluginConfigurationTests.CreateFullConfiguration());
        return new RecordingDevicePluginContext(
            configurationValues: new Dictionary<string, string>
            {
                [PlcConfigurationService.ConfigurationKey] = json
            });
    }

    private static FakePlcClientFactory
        CreateSuccessfulPlcClientFactory()
        => new()
        {
            ClientFactoryByPortName = _ => new FakePlcClient
            {
                ReadHandler = static (_, _) =>
                    Task.FromResult(
                        new PlcReadResult(true, [0])),
                WriteHandler = static (_, _, _) =>
                    Task.FromResult(true)
            }
        };

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var timeoutAt = DateTimeOffset.UtcNow
            + TimeSpan.FromSeconds(2);
        while (!condition())
        {
            if (DateTimeOffset.UtcNow >= timeoutAt)
            {
                throw new TimeoutException(
                    "等待 PLC 插件连接状态稳定超时。");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(10))
                .ConfigureAwait(false);
        }
    }
}

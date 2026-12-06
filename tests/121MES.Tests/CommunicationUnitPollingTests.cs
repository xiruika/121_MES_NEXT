using System.Reflection;
using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class CommunicationUnitPollingTests
{
    [Fact]
    public async Task Polling_ExecutesFirstBatchInPortRegistrationOrder()
    {
        var calls = new List<string>();
        var client = new FakePlcClient
        {
            ReadHandler = (address, _) =>
            {
                calls.Add($"read:{address.AddrLabel}");
                return Task.FromResult(
                    new PlcReadResult(true, [0]));
            },
            WriteHandler = (address, value, _) =>
            {
                calls.Add($"write:{address.AddrLabel}={value}");
                return Task.FromResult(true);
            }
        };
        var factory = new FakePlcClientFactory
        {
            ClientFactory = () => client
        };
        var log = new RecordingLogService();
        var timeProvider = new ManualTimeProvider();
        var registeredUnits = new List<IPlcCommunicationUnit>();
        await using var manager = new PlcPortManager(
            factory,
            log,
            timeProvider);

        var port = manager.RegisterPort(
            CreateOptions(),
            portClient =>
            {
                Assert.Same(client, portClient);
                var heartbeat = new ComUnit_HeartBeat(
                    portClient,
                    new ComUnit_HeartBeatOptions
                    {
                        Key = "heartbeat.order",
                        Address_Send =
                            SimulatedAddress.Create("order.heartbeat"),
                        CycleTime = 250
                    },
                    timeProvider);
                var acq = new ComUnit_AcqSignal(
                    portClient,
                    new ComUnit_AcqSignalOptions
                    {
                        Key = "acq.order",
                        Address_Acq =
                            SimulatedAddress.Create("order.acq")
                    });
                var scan = new ComUnit_ScanSignal(
                    portClient,
                    new ComUnit_ScanSignalOptions
                    {
                        Key = "scan.order",
                        Address_Acq =
                            SimulatedAddress.Create("order.scan")
                    },
                    timeProvider);
                registeredUnits.AddRange([heartbeat, acq, scan]);
                return registeredUnits;
            });

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        timeProvider.Advance(TimeSpan.FromMilliseconds(251));
        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Equal(
            [
                "write:order.heartbeat=1",
                "read:order.acq",
                "read:order.scan"
            ],
            calls);
        Assert.Single(factory.CreatedClients);
        Assert.Same(client, factory.LastClient);
        Assert.All(
            registeredUnits,
            unit => Assert.Same(client, GetInjectedClient(unit)));
        Assert.Equal(1, client.WriteCount);
        Assert.Equal(2, client.ReadCount);
    }

    [Fact]
    public async Task Polling_WhenPlcDisconnectedDoesNotRunAnyUnit()
    {
        var client = new FakePlcClient();
        var factory = new FakePlcClientFactory
        {
            ClientFactory = () => client
        };
        var log = new RecordingLogService();
        await using var manager = new PlcPortManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions("DisconnectedPort"),
            portClient =>
            {
                Assert.Same(client, portClient);
                return
                [
                    new ComUnit_AcqSignal(
                        portClient,
                        new ComUnit_AcqSignalOptions
                        {
                            Key = "acq.disconnected",
                            Address_Acq =
                                SimulatedAddress.Create(
                                    "disconnected.acq")
                        })
                ];
            });

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        client.IsConnected = false;

        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Equal(0, client.ReadCount);
        Assert.Equal(0, client.WriteCount);
    }

    [Fact]
    public async Task Polling_AfterStopAndStart_ReusesClientAndUnits()
    {
        IPlcClient? factoryClient = null;
        FakePlcClient? createdClient = null;
        var factory = new FakePlcClientFactory
        {
            ClientFactory = () =>
            {
                var client = new FakePlcClient
                {
                    ReadHandler = (_, _) =>
                        Task.FromResult(
                            new PlcReadResult(true, [0])),
                    WriteHandler = (_, _, _) =>
                        Task.FromResult(true)
                };
                factoryClient = client;
                createdClient = client;
                return client;
            }
        };
        var log = new RecordingLogService();
        await using var manager = new PlcPortManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions("RestartPort"),
            client =>
            {
                Assert.Same(factoryClient, client);
                return
                [
                    new ComUnit_AcqSignal(
                        client,
                        new ComUnit_AcqSignalOptions
                        {
                            Key = "acq.restart",
                            Address_Acq =
                                SimulatedAddress.Create(
                                    "restart.acq")
                        })
                ];
            });
        var sharedClient = createdClient
            ?? throw new InvalidOperationException(
                "客户端未被创建。");

        await manager.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => sharedClient.ReadCount >= 1);
        await manager.StopAsync(CancellationToken.None);

        var readCountAfterStop = sharedClient.ReadCount;
        await Task.Delay(TimeSpan.FromMilliseconds(50));

        Assert.Equal(readCountAfterStop, sharedClient.ReadCount);
        Assert.Equal(0, sharedClient.DisposeCount);
        Assert.Equal(PlcConnectionState.Disconnected, port.State);

        await manager.StartAsync(CancellationToken.None);
        await WaitUntilAsync(
            () => sharedClient.ReadCount > readCountAfterStop);

        Assert.Same(factoryClient, sharedClient);
        Assert.Single(factory.CreatedClients);
        Assert.Equal(0, sharedClient.DisposeCount);
        Assert.Equal(2, sharedClient.ConnectCount);

        await manager.StopAsync(CancellationToken.None);
    }

    private static PlcPortOptions CreateOptions(
        string name = "OrderPort")
        => new()
        {
            Name = name,
            Kind = PlcPortKind.Signal,
            Connection = new PlcConnectionSettings
            {
                PlcType = PlcProtocol.OmronEip,
                RemoteIp = "192.168.3.100",
                RemotePort = 44818,
                LocalIp = "192.168.3.161",
                LocalPort = 8000,
                PingNum = 3,
                PingTimeout = 3000
            },
            PollInterval = PlcLegacyTiming.DefaultPollInterval
        };

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var timeoutAt = DateTimeOffset.UtcNow
            + TimeSpan.FromSeconds(2);

        while (!condition())
        {
            if (DateTimeOffset.UtcNow >= timeoutAt)
            {
                throw new TimeoutException("等待 PLC 轮询状态超时。");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(10))
                .ConfigureAwait(false);
        }
    }

    private static IPlcClient GetInjectedClient(
        IPlcCommunicationUnit unit)
    {
        var field = unit.GetType().GetField(
            "_client",
            BindingFlags.Instance | BindingFlags.NonPublic);
        return Assert.IsAssignableFrom<IPlcClient>(
            field?.GetValue(unit));
    }
}

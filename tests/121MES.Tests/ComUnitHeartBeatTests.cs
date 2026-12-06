using System.Reflection;
using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ComUnitHeartBeatTests
{
    [Fact]
    public async Task Execute_WritesOneAfterStrictlyExceedingCycleTime()
    {
        var address = SimulatedAddress.Create("heartbeat.send");
        var client = new LegacyPlcSimulator();
        var timeProvider = new ManualTimeProvider();
        var unit = new ComUnit_HeartBeat(
            client,
            new ComUnit_HeartBeatOptions
            {
                Address_Send = address,
                CycleTime = 250
            },
            timeProvider);

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Empty(client.Operations);

        timeProvider.Advance(TimeSpan.FromMilliseconds(250));
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Empty(client.Operations);

        timeProvider.Advance(TimeSpan.FromMilliseconds(1));
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(["write:heartbeat.send=1"], client.Operations);
    }

    [Fact]
    public async Task Execute_WriteFailureIsReturnedAndTimestampStillAdvances()
    {
        var address = SimulatedAddress.Create("heartbeat.failure");
        var client = new LegacyPlcSimulator();
        client.FailWrite(address);
        var timeProvider = new ManualTimeProvider();
        var unit = new ComUnit_HeartBeat(
            client,
            new ComUnit_HeartBeatOptions
            {
                Address_Send = address,
                CycleTime = 250
            },
            timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(251));

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(["write:heartbeat.failure=1"], client.Operations);
    }

    [Fact]
    public async Task Execute_MissingAddressReturnsFalseWithoutIo()
    {
        var client = new LegacyPlcSimulator();
        var unit = new ComUnit_HeartBeat(
            client,
            new ComUnit_HeartBeatOptions());

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    [Fact]
    public void Addresses_PreserveLegacyHeartbeatField()
    {
        var client = new LegacyPlcSimulator();
        var address = SimulatedAddress.Create("heartbeat.field");
        var unit = new ComUnit_HeartBeat(
            client,
            new ComUnit_HeartBeatOptions
            {
                Address_Send = address
            });

        var configuration = Assert.Single(unit.Addresses);
        Assert.Equal("Address_Send", configuration.Name);
        Assert.Equal("heartbeat.field", configuration.Address);
        Assert.Equal(ComUnitAddressAccess.Write, configuration.Access);
    }

    [Fact]
    public void Registration_WhenDisabled_CreatesNoHeartbeatUnit()
    {
        var client = new FakePlcClient();

        var units = PlcCommunicationUnitRegistration.CreateHeartBeat(
            client,
            new ComUnit_HeartBeatOptions
            {
                IsEnabled = false,
                Address_Send = SimulatedAddress.Create("heartbeat.disabled")
            },
            new ManualTimeProvider());

        Assert.Empty(units);
        Assert.Equal(0, client.ReadCount);
        Assert.Equal(0, client.WriteCount);
    }

    [Fact]
    public async Task Registration_WhenDisabled_DoesNotPollHeartbeat()
    {
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        var timeProvider = new ManualTimeProvider();
        await using var manager = new PlcPortManager(
            factory,
            log,
            timeProvider);
        var port = manager.RegisterPort(
            CreateOptions("DisabledHeartbeatPort"),
            client => PlcCommunicationUnitRegistration.CreateHeartBeat(
                client,
                new ComUnit_HeartBeatOptions
                {
                    IsEnabled = false,
                    Address_Send =
                        SimulatedAddress.Create(
                            "heartbeat.disabled.poll")
                },
                timeProvider));
        var client = factory.LastClient;
        var registeredUnits = GetRegisteredUnits(port);

        Assert.Empty(registeredUnits);
        Assert.True(await port.ConnectAsync(CancellationToken.None));
        timeProvider.Advance(TimeSpan.FromMilliseconds(251));
        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Single(factory.CreatedClients);
        Assert.Same(client, factory.LastClient);
        Assert.Equal(0, client.WriteCount);
    }

    [Fact]
    public async Task Registration_WhenEnabled_UsesSharedPortClient()
    {
        IPlcClient? registeredClient = null;
        string? lastWriteValue = null;
        var factory = new FakePlcClientFactory
        {
            ClientFactory = () => new FakePlcClient
            {
                WriteHandler = (_, value, _) =>
                {
                    lastWriteValue = value;
                    return Task.FromResult(true);
                }
            }
        };
        var log = new RecordingLogService();
        var timeProvider = new ManualTimeProvider();
        await using var manager = new PlcPortManager(
            factory,
            log,
            timeProvider);
        var address =
            SimulatedAddress.Create("heartbeat.enabled.poll");
        var port = manager.RegisterPort(
            CreateOptions("EnabledHeartbeatPort"),
            client =>
            {
                registeredClient = client;
                return PlcCommunicationUnitRegistration.CreateHeartBeat(
                    client,
                    new ComUnit_HeartBeatOptions
                    {
                        IsEnabled = true,
                        Address_Send = address
                    },
                    timeProvider);
            });
        var portClient = Assert.Single(factory.CreatedClients);

        Assert.Same(portClient, registeredClient);
        Assert.True(await port.ConnectAsync(CancellationToken.None));
        timeProvider.Advance(TimeSpan.FromMilliseconds(251));
        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Single(factory.CreatedClients);
        Assert.Same(portClient, factory.LastClient);
        Assert.Equal(1, portClient.ConnectCount);
        Assert.Equal(1, portClient.WriteCount);
        Assert.Equal("1", lastWriteValue);
    }

    [Fact]
    public async Task StopThenDisposeClient_PreventsFurtherHeartbeatIo()
    {
        var address = SimulatedAddress.Create("heartbeat.stopped");
        var client = new FakePlcClient
        {
            WriteHandler = (_, _, _) => Task.FromResult(true)
        };
        var timeProvider = new ManualTimeProvider();
        var unit = new ComUnit_HeartBeat(
            client,
            new ComUnit_HeartBeatOptions
            {
                Address_Send = address,
                CycleTime = 250
            },
            timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(251));

        await unit.StopAsync(CancellationToken.None);
        await client.DisposeAsync();
        var readCount = client.ReadCount;
        var writeCount = client.WriteCount;

        Assert.False(
            await unit.ExecuteAsync(CancellationToken.None));
        Assert.False(
            await unit.WriteAsync(
                "1",
                null,
                CancellationToken.None));
        Assert.Equal(readCount, client.ReadCount);
        Assert.Equal(writeCount, client.WriteCount);
    }

    private static PlcPortOptions CreateOptions(string name)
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

    private static IReadOnlyList<IPlcCommunicationUnit>
        GetRegisteredUnits(PlcPort port)
    {
        var field = typeof(PlcPort).GetField(
            "_communicationUnits",
            BindingFlags.Instance | BindingFlags.NonPublic);
        return Assert.IsAssignableFrom<IPlcCommunicationUnit[]>(
            field?.GetValue(port));
    }
}

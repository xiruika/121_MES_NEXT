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
        await using var manager = new PlcPortManager(
            factory,
            log,
            timeProvider);

        var heartbeat = new ComUnit_HeartBeat(
            client,
            new ComUnit_HeartBeatOptions
            {
                Key = "heartbeat.order",
                Address_Send =
                    SimulatedAddress.Create("order.heartbeat"),
                CycleTime = 250
            },
            timeProvider);
        var acq = new ComUnit_AcqSignal(
            client,
            new ComUnit_AcqSignalOptions
            {
                Key = "acq.order",
                Address_Acq =
                    SimulatedAddress.Create("order.acq")
            });
        var scan = new ComUnit_ScanSignal(
            client,
            new ComUnit_ScanSignalOptions
            {
                Key = "scan.order",
                Address_Acq =
                    SimulatedAddress.Create("order.scan")
            },
            timeProvider);
        var port = manager.RegisterPort(
            CreateOptions(),
            [heartbeat, acq, scan]);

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
        var unit = new ComUnit_AcqSignal(
            client,
            new ComUnit_AcqSignalOptions
            {
                Key = "acq.disconnected",
                Address_Acq =
                    SimulatedAddress.Create("disconnected.acq")
            });
        var port = manager.RegisterPort(
            CreateOptions("DisconnectedPort"),
            [unit]);

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        client.IsConnected = false;

        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Equal(0, client.ReadCount);
        Assert.Equal(0, client.WriteCount);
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
}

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
}

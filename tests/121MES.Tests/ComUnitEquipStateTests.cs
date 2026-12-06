using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ComUnitEquipStateTests
{
    [Fact]
    public async Task Execute_FirstIntegerStatePublishesChange()
    {
        var address = SimulatedAddress.Create("equip.state");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(address, 1);
        var timeProvider = new ManualTimeProvider();
        var unit = new ComUnit_EquipState(
            client,
            new ComUnit_EquipStateOptions
            {
                Addr_EquipState = address
            },
            timeProvider);
        var changes = new List<EquipStateChangedData>();
        unit.EquipStateChanged += changes.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(["read:equip.state"], client.Operations);
        Assert.Equal(1, unit.EquipState);
        var change = Assert.Single(changes);
        Assert.Null(change.PreviousState);
        Assert.Equal(1, change.State);
        Assert.Equal(timeProvider.GetUtcNow(), change.Time);
    }

    [Fact]
    public async Task Execute_InitialEqualStateIsNotPublished()
    {
        var address = SimulatedAddress.Create("equip.initial");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(address, 2);
        var unit = new ComUnit_EquipState(
            client,
            new ComUnit_EquipStateOptions
            {
                Addr_EquipState = address,
                InitialState = 2
            });
        var changes = 0;
        unit.EquipStateChanged += _ => changes++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(0, changes);
        Assert.Equal(2, unit.EquipState);
    }

    [Fact]
    public async Task Execute_StateChangePublishesPreviousAndCurrent()
    {
        var address = SimulatedAddress.Create("equip.change");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(address, 1);
        var unit = new ComUnit_EquipState(
            client,
            new ComUnit_EquipStateOptions
            {
                Addr_EquipState = address,
                InitialState = 1
            });
        var changes = new List<EquipStateChangedData>();
        unit.EquipStateChanged += changes.Add;

        client.SetReadValue(address, 3);
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        var change = Assert.Single(changes);
        Assert.Equal(1, change.PreviousState);
        Assert.Equal(3, change.State);
    }

    [Fact]
    public async Task Execute_RepeatedSameStateDoesNotPublishAgain()
    {
        var address = SimulatedAddress.Create("equip.repeat");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(address, 1);
        var unit = new ComUnit_EquipState(
            client,
            new ComUnit_EquipStateOptions
            {
                Addr_EquipState = address
            });
        var changes = 0;
        unit.EquipStateChanged += _ => changes++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(1, changes);
        Assert.Equal(
            ["read:equip.repeat", "read:equip.repeat"],
            client.Operations);
    }

    [Fact]
    public async Task Execute_NonIntegerStateReturnsFalseWithoutChange()
    {
        var address = SimulatedAddress.Create("equip.type");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(address, "1");
        var unit = new ComUnit_EquipState(
            client,
            new ComUnit_EquipStateOptions
            {
                Addr_EquipState = address
            });
        var changes = 0;
        unit.EquipStateChanged += _ => changes++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Null(unit.EquipState);
        Assert.Equal(0, changes);
    }

    [Fact]
    public async Task Execute_EmptyStateAddressReturnsFalseWithoutIo()
    {
        var client = new LegacyPlcSimulator();
        var unit = new ComUnit_EquipState(
            client,
            new ComUnit_EquipStateOptions());

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    [Fact]
    public async Task Execute_EmptyStateAddressLabelReturnsFalseWithoutIo()
    {
        var client = new LegacyPlcSimulator();
        var unit = new ComUnit_EquipState(
            client,
            new ComUnit_EquipStateOptions
            {
                Addr_EquipState = new PLC.AddrInfo
                {
                    AddrLabel = string.Empty
                }
            });

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    [Fact]
    public async Task Execute_ReadFailureReturnsFalseWithoutChange()
    {
        var address = SimulatedAddress.Create("equip.failure");
        var client = new LegacyPlcSimulator();
        client.FailRead(address);
        var unit = new ComUnit_EquipState(
            client,
            new ComUnit_EquipStateOptions
            {
                Addr_EquipState = address
            });
        var changes = 0;
        unit.EquipStateChanged += _ => changes++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(["read:equip.failure"], client.Operations);
        Assert.Equal(0, changes);
    }

    [Fact]
    public async Task Execute_EmptyReadValuesReturnsFalse()
    {
        var address = SimulatedAddress.Create("equip.empty");
        var client = new LegacyPlcSimulator();
        var unit = new ComUnit_EquipState(
            client,
            new ComUnit_EquipStateOptions
            {
                Addr_EquipState = address
            });

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(["read:equip.empty"], client.Operations);
    }

    [Fact]
    public async Task Execute_CommunicationExceptionMarksUnitFaulted()
    {
        var client = new FakePlcClient
        {
            ReadHandler = (_, _) =>
                throw new InvalidOperationException("PLC read failed")
        };
        var unit = new ComUnit_EquipState(
            client,
            new ComUnit_EquipStateOptions
            {
                Addr_EquipState =
                    SimulatedAddress.Create("equip.exception")
            });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => unit.ExecuteAsync(CancellationToken.None).AsTask());

        Assert.Equal("PLC read failed", exception.Message);
        Assert.Equal(ComUnitRuntimeState.Faulted, unit.State);
        Assert.Equal(ComUnitOperation.Execute, unit.LastError?.Operation);
    }
}

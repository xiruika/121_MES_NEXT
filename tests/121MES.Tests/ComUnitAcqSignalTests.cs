using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ComUnitAcqSignalTests
{
    [Fact]
    public async Task Execute_TriggerOneResetsBeforeDispatchAndReturnsTrue()
    {
        var trigger = SimulatedAddress.Create("acq.trigger");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(trigger, 1);
        var unit = CreateUnit(
            client,
            new ComUnit_AcqSignalOptions
            {
                Address_Acq = trigger,
                DeviceID = 12,
                OrderID = 34
            });
        var received = new List<AcqSignalData>();
        unit.OrderInfoReceived += received.Add;

        var succeeded = await unit.ExecuteAsync(CancellationToken.None);

        Assert.True(succeeded);
        Assert.Equal(
            ["read:acq.trigger", "write:acq.trigger=0"],
            client.Operations);
        Assert.Equal([new AcqSignalData(12, 34)], received);
        Assert.Equal(["0"], client.GetValue(trigger));
    }

    [Fact]
    public async Task Execute_IsResetFalse_DispatchesWithoutResetWrite()
    {
        var trigger = SimulatedAddress.Create("acq.noReset");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(trigger, 1);
        var unit = CreateUnit(
            client,
            new ComUnit_AcqSignalOptions
            {
                Address_Acq = trigger,
                IsReset = false
            });
        var received = 0;
        unit.OrderInfoReceived += _ => received++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(["read:acq.noReset"], client.Operations);
        Assert.Equal(1, received);
        Assert.Equal([1], client.GetValue(trigger));
    }

    [Fact]
    public async Task Execute_ResetFailureStillDispatchesAndReturnsFalse()
    {
        var trigger = SimulatedAddress.Create("acq.resetFailure");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(trigger, 1);
        client.FailWrite(trigger);
        var unit = CreateUnit(
            client,
            new ComUnit_AcqSignalOptions
            {
                Address_Acq = trigger
            });
        var received = 0;
        unit.OrderInfoReceived += _ => received++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            ["read:acq.resetFailure", "write:acq.resetFailure=0"],
            client.Operations);
        Assert.Equal(1, received);
    }

    [Fact]
    public async Task Execute_NonIntegerTriggerIsIgnored()
    {
        var trigger = SimulatedAddress.Create("acq.nonInteger");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(trigger, "1");
        var unit = CreateUnit(
            client,
            new ComUnit_AcqSignalOptions
            {
                Address_Acq = trigger
            });
        var received = 0;
        unit.OrderInfoReceived += _ => received++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(["read:acq.nonInteger"], client.Operations);
        Assert.Equal(0, received);
    }

    [Fact]
    public async Task Execute_ReadFailureDoesNotResetOrDispatch()
    {
        var trigger = SimulatedAddress.Create("acq.readFailure");
        var client = new LegacyPlcSimulator();
        client.FailRead(trigger);
        var unit = CreateUnit(
            client,
            new ComUnit_AcqSignalOptions
            {
                Address_Acq = trigger
            });
        var received = 0;
        unit.OrderInfoReceived += _ => received++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(["read:acq.readFailure"], client.Operations);
        Assert.Equal(0, received);
    }

    [Fact]
    public async Task Execute_RepeatedTriggersKeepLegacyBehaviorWithoutDeduplication()
    {
        var trigger = SimulatedAddress.Create("acq.repeat");
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_AcqSignalOptions
            {
                Address_Acq = trigger,
                DeviceID = 7,
                OrderID = 9
            });
        var received = new List<AcqSignalData>();
        unit.OrderInfoReceived += received.Add;

        client.SetReadValue(trigger, 1);
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        client.SetReadValue(trigger, 1);
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(2, received.Count);
        Assert.Equal(
            [
                "read:acq.repeat",
                "write:acq.repeat=0",
                "read:acq.repeat",
                "write:acq.repeat=0"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Write_SuccessWritesDataThenOriginalSuccessCode()
    {
        var dataAddress = SimulatedAddress.Create("acq.data");
        var resultAddress = SimulatedAddress.Create("acq.result");
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_AcqSignalOptions
            {
                IsSendData = true,
                Address_Data = dataAddress,
                IsSendResult = true,
                Address_Result = resultAddress
            });

        Assert.True(
            await unit.WriteAsync(
                "1",
                ["ABC;DEF"],
                CancellationToken.None));

        Assert.Equal(
            [
                "write:acq.data=ABC,DEF",
                "write:acq.result=1"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Write_DataFailureRewritesResultToLegacyFailureCodeTwo()
    {
        var dataAddress = SimulatedAddress.Create("acq.fail.data");
        var resultAddress = SimulatedAddress.Create("acq.fail.result");
        var client = new LegacyPlcSimulator();
        client.FailWrite(dataAddress);
        var unit = CreateUnit(
            client,
            new ComUnit_AcqSignalOptions
            {
                IsSendData = true,
                Address_Data = dataAddress,
                IsSendResult = true,
                Address_Result = resultAddress
            });

        Assert.False(
            await unit.WriteAsync(
                "1",
                ["ABC"],
                CancellationToken.None));

        Assert.Equal(
            [
                "write:acq.fail.data=ABC",
                "write:acq.fail.result=2"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Write_DataLengthMismatchWritesDataThenFailureCodeTwo()
    {
        var dataAddress = SimulatedAddress.Create("acq.length.data");
        var resultAddress = SimulatedAddress.Create("acq.length.result");
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_AcqSignalOptions
            {
                IsSendData = true,
                Address_Data = dataAddress,
                DataLength = 2,
                IsSendResult = true,
                Address_Result = resultAddress
            });

        Assert.True(
            await unit.WriteAsync(
                "1",
                ["ABCD"],
                CancellationToken.None));

        Assert.Equal(
            [
                "write:acq.length.data=ABCD",
                "write:acq.length.result=2"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Write_DataProcessUsesConfiguredIndexOrder()
    {
        var dataAddress = SimulatedAddress.Create("acq.process.data");
        var resultAddress = SimulatedAddress.Create("acq.process.result");
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_AcqSignalOptions
            {
                IsSendData = true,
                Address_Data = dataAddress,
                IsDataProcess = true,
                DataProcessMode = "2,1",
                IsSendResult = true,
                Address_Result = resultAddress
            });

        Assert.True(
            await unit.WriteAsync(
                "1",
                ["A,B,C"],
                CancellationToken.None));

        Assert.Equal(
            [
                "write:acq.process.data=C,B",
                "write:acq.process.result=1"
            ],
            client.Operations);
    }

    [Fact]
    public async Task DisabledUnit_DoesNotReadOrWrite()
    {
        var trigger = SimulatedAddress.Create("acq.disabled");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(trigger, 1);
        var unit = CreateUnit(
            client,
            new ComUnit_AcqSignalOptions
            {
                Address_Acq = trigger
            },
            isEnabled: false);

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.False(
            await unit.WriteAsync(
                "1",
                ["ABC"],
                CancellationToken.None));

        Assert.Empty(client.Operations);
    }

    [Fact]
    public void Addresses_PreserveAllLegacyFieldsAndDirections()
    {
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_AcqSignalOptions
            {
                Address_Acq = SimulatedAddress.Create("acq.field.trigger"),
                Address_Result = SimulatedAddress.Create("acq.field.result"),
                Address_Data = SimulatedAddress.Create("acq.field.data")
            });

        Assert.Equal(
            ["Address_Acq", "Address_Result", "Address_Data"],
            unit.Addresses.Select(address => address.Name));
        Assert.Equal(
            [
                "acq.field.trigger",
                "acq.field.result",
                "acq.field.data"
            ],
            unit.Addresses.Select(address => address.Address));
        Assert.Equal(
            [
                ComUnitAddressAccess.ReadWrite,
                ComUnitAddressAccess.Write,
                ComUnitAddressAccess.Write
            ],
            unit.Addresses.Select(address => address.Access));
    }

    private static ComUnit_AcqSignal CreateUnit(
        LegacyPlcSimulator client,
        ComUnit_AcqSignalOptions options,
        bool isEnabled = true)
    {
        var unit = new ComUnit_AcqSignal(client, options);
        unit.IsEnabled = isEnabled;
        return unit;
    }
}

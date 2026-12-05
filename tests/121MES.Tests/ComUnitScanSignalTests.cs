using System.Globalization;
using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ComUnitScanSignalTests
{
    [Fact]
    public async Task Execute_ScanTriggerResetsAndDispatchesWithLegacyPayload()
    {
        var trigger = SimulatedAddress.Create("scan.trigger");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(trigger, 1);
        var timeProvider = new ManualTimeProvider();
        var unit = CreateUnit(
            client,
            new ComUnit_ScanSignalOptions
            {
                Address_Acq = trigger,
                DeviceID = 8,
                ScanType = EScanType.CatCoil,
                FoolProofTime = 5000
            },
            timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(5001));
        var received = new List<ScanSignalData>();
        unit.ScanSignalReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            ["read:scan.trigger", "write:scan.trigger=0"],
            client.Operations);
        var signal = Assert.Single(received);
        Assert.True(signal.ValidFlag);
        Assert.Equal(8, signal.DeviceID);
        Assert.Equal(EScanType.CatCoil, signal.ScanType);
    }

    [Fact]
    public async Task Execute_DuplicateScanStillResetsButSuppressesBusinessEvent()
    {
        var trigger = SimulatedAddress.Create("scan.duplicate");
        var client = new LegacyPlcSimulator();
        var timeProvider = new ManualTimeProvider();
        var unit = CreateUnit(
            client,
            new ComUnit_ScanSignalOptions
            {
                Address_Acq = trigger,
                FoolProofTime = 5000
            },
            timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(5001));
        var received = 0;
        unit.ScanSignalReceived += _ => received++;

        client.SetReadValue(trigger, 1);
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        client.SetReadValue(trigger, 1);
        timeProvider.Advance(TimeSpan.FromMilliseconds(100));
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(1, received);
        Assert.Equal(
            [
                "read:scan.duplicate",
                "write:scan.duplicate=0",
                "read:scan.duplicate",
                "write:scan.duplicate=0"
            ],
            client.Operations);

        timeProvider.Advance(TimeSpan.FromMilliseconds(5001));
        client.SetReadValue(trigger, 1);
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(2, received);
    }

    [Fact]
    public async Task Execute_ScanResetCanBeDisabledWithoutChangingTrigger()
    {
        var trigger = SimulatedAddress.Create("scan.noReset");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(trigger, 1);
        var timeProvider = new ManualTimeProvider();
        var unit = CreateUnit(
            client,
            new ComUnit_ScanSignalOptions
            {
                Address_Acq = trigger,
                IsReset = false
            },
            timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(5001));
        var received = 0;
        unit.ScanSignalReceived += _ => received++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(["read:scan.noReset"], client.Operations);
        Assert.Equal(1, received);
        Assert.Equal([1], client.GetValue(trigger));
    }

    [Fact]
    public async Task Execute_ResetFailureStillDispatchesAndReturnsFalse()
    {
        var trigger = SimulatedAddress.Create("scan.resetFailure");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(trigger, 1);
        client.FailWrite(trigger);
        var timeProvider = new ManualTimeProvider();
        var unit = CreateUnit(
            client,
            new ComUnit_ScanSignalOptions
            {
                Address_Acq = trigger
            },
            timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(5001));
        var received = 0;
        unit.ScanSignalReceived += _ => received++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                "read:scan.resetFailure",
                "write:scan.resetFailure=0"
            ],
            client.Operations);
        Assert.Equal(1, received);
    }

    [Fact]
    public async Task Execute_UnloadReadsCodeThenQuantityAndDispatchesScaledQuantity()
    {
        var unload = SimulatedAddress.Create("scan.unload");
        var code = SimulatedAddress.Create("scan.unload.code");
        var quantity = SimulatedAddress.Create("scan.unload.qty");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(unload, 1);
        client.SetReadValue(code, "MATERIAL-001");
        client.SetReadValue(quantity, 12345);
        var unit = CreateUnit(
            client,
            new ComUnit_ScanSignalOptions
            {
                Address_Unload = unload,
                Address_UnloadCode = code,
                Address_UnloadQty = quantity,
                ScanType = EScanType.C_Sepa
            });
        var received = new List<EquipUnloadData>();
        unit.UnloadSignalReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                "read:scan.unload",
                "write:scan.unload=0",
                "read:scan.unload.code",
                "read:scan.unload.qty"
            ],
            client.Operations);
        var data = Assert.Single(received);
        Assert.Equal(0, data.DataType);
        Assert.Equal("MATERIAL-001", data.Code);
        Assert.Equal(
            123.45,
            double.Parse(data.Qty, CultureInfo.CurrentCulture),
            precision: 3);
        Assert.Equal(EScanType.C_Sepa, data.ScanType);
    }

    [Fact]
    public async Task Execute_UnloadDataReadFailureDoesNotDispatch()
    {
        var unload = SimulatedAddress.Create("scan.failure.unload");
        var code = SimulatedAddress.Create("scan.failure.code");
        var quantity = SimulatedAddress.Create("scan.failure.qty");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(unload, 1);
        client.FailRead(code);
        client.SetReadValue(quantity, 100);
        var unit = CreateUnit(
            client,
            new ComUnit_ScanSignalOptions
            {
                Address_Unload = unload,
                Address_UnloadCode = code,
                Address_UnloadQty = quantity
            });
        var received = 0;
        unit.UnloadSignalReceived += _ => received++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(0, received);
        Assert.Equal(
            [
                "read:scan.failure.unload",
                "write:scan.failure.unload=0",
                "read:scan.failure.code",
                "read:scan.failure.qty"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Write_WithDataWritesBarcodeQuantityThenOriginalResult()
    {
        var data = SimulatedAddress.Create("scan.write.data");
        var quantity = SimulatedAddress.Create("scan.write.qty");
        var result = SimulatedAddress.Create("scan.write.result");
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_ScanSignalOptions
            {
                IsSendData = true,
                Address_Data = data,
                IsSendQty = true,
                Address_Qty = quantity,
                IsSendResult = true,
                Address_Result = result
            });

        Assert.True(
            await unit.WriteAsync(
                "1",
                ["CODE", "25.50"],
                CancellationToken.None));

        Assert.Equal(
            [
                "write:scan.write.data=CODE",
                "write:scan.write.qty=25.50",
                "write:scan.write.result=1"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Write_QuantityFailureStopsBeforeResultAddress()
    {
        var data = SimulatedAddress.Create("scan.fail.data");
        var quantity = SimulatedAddress.Create("scan.fail.qty");
        var result = SimulatedAddress.Create("scan.fail.result");
        var client = new LegacyPlcSimulator();
        client.FailWrite(quantity);
        var unit = CreateUnit(
            client,
            new ComUnit_ScanSignalOptions
            {
                IsSendData = true,
                Address_Data = data,
                IsSendQty = true,
                Address_Qty = quantity,
                IsSendResult = true,
                Address_Result = result
            });

        Assert.False(
            await unit.WriteAsync(
                "1",
                ["CODE", "25.50"],
                CancellationToken.None));

        Assert.Equal(
            [
                "write:scan.fail.data=CODE",
                "write:scan.fail.qty=25.50"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Write_NullDataUsesUnloadResultAddress()
    {
        var unloadResult =
            SimulatedAddress.Create("scan.unload.result");
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_ScanSignalOptions
            {
                IsSendUnloadResult = true,
                Address_UnloadResult = unloadResult
            });

        Assert.True(
            await unit.WriteAsync(
                "2",
                null,
                CancellationToken.None));

        Assert.Equal(
            ["write:scan.unload.result=2"],
            client.Operations);
    }

    [Fact]
    public async Task Write_CodeLengthIsNotAppliedToScanBarcode()
    {
        var data = SimulatedAddress.Create("scan.length.data");
        var quantity = SimulatedAddress.Create("scan.length.qty");
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_ScanSignalOptions
            {
                CodeLength = 18,
                IsSendData = true,
                Address_Data = data,
                IsSendQty = true,
                Address_Qty = quantity
            });

        Assert.True(
            await unit.WriteAsync(
                "1",
                ["X", "1"],
                CancellationToken.None));

        Assert.Equal(
            [
                "write:scan.length.data=X",
                "write:scan.length.qty=1"
            ],
            client.Operations);
    }

    [Fact]
    public void Addresses_PreserveAllLegacyScanFieldsAndDirections()
    {
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_ScanSignalOptions
            {
                Address_Acq = SimulatedAddress.Create("scan.field.acq"),
                Address_Unload =
                    SimulatedAddress.Create("scan.field.unload"),
                Address_UnloadCode =
                    SimulatedAddress.Create("scan.field.unloadCode"),
                Address_UnloadQty =
                    SimulatedAddress.Create("scan.field.unloadQty"),
                Address_Result =
                    SimulatedAddress.Create("scan.field.result"),
                Address_Data =
                    SimulatedAddress.Create("scan.field.data"),
                Address_Qty =
                    SimulatedAddress.Create("scan.field.qty"),
                Address_UnloadResult =
                    SimulatedAddress.Create("scan.field.unloadResult")
            });

        Assert.Equal(
            [
                "Address_Acq",
                "Address_Unload",
                "Address_UnloadCode",
                "Address_UnloadQty",
                "Address_Result",
                "Address_Data",
                "Address_Qty",
                "Address_UnloadResult"
            ],
            unit.Addresses.Select(address => address.Name));
        Assert.Equal(
            [
                ComUnitAddressAccess.ReadWrite,
                ComUnitAddressAccess.ReadWrite,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Write,
                ComUnitAddressAccess.Write,
                ComUnitAddressAccess.Write,
                ComUnitAddressAccess.Write
            ],
            unit.Addresses.Select(address => address.Access));
        Assert.All(
            unit.Addresses,
            address => Assert.True(address.IsConfigured));
        Assert.Equal(
            [
                "scan.field.acq",
                "scan.field.unload",
                "scan.field.unloadCode",
                "scan.field.unloadQty",
                "scan.field.result",
                "scan.field.data",
                "scan.field.qty",
                "scan.field.unloadResult"
            ],
            unit.Addresses.Select(address => address.Address));
    }

    [Fact]
    public void EScanType_PreservesLegacyNumericValues()
    {
        var expected = new Dictionary<EScanType, int>
        {
            [EScanType.AnoTabCut] = -2,
            [EScanType.AnoElecCut] = -3,
            [EScanType.CatTabCut] = -4,
            [EScanType.CatElecCut] = -5,
            [EScanType.C_SepaCut] = -6,
            [EScanType.D_SepaCut] = -7,
            [EScanType.E_SepaCut] = -8,
            [EScanType.CodeTapeCut] = -9,
            [EScanType.None] = -1,
            [EScanType.AnoCoil] = 0,
            [EScanType.CatCoil] = 1,
            [EScanType.C_Sepa] = 2,
            [EScanType.D_Sepa] = 3,
            [EScanType.E_Sepa] = 4,
            [EScanType.C_Tape] = 5,
            [EScanType.D_Tape] = 6,
            [EScanType.E_Tape] = 7,
            [EScanType.AnoOrder] = 8,
            [EScanType.CatOrder] = 9,
            [EScanType.C_Tape2] = 10,
            [EScanType.D_Tape2] = 11,
            [EScanType.E_Tape2] = 12,
            [EScanType.AnoCoil2] = 13,
            [EScanType.CatCoil2] = 14,
            [EScanType.C_Sepa2] = 15,
            [EScanType.D_Sepa2] = 16,
            [EScanType.E_Sepa2] = 17
        };

        Assert.Equal(
            expected.Count,
            Enum.GetValues<EScanType>().Length);
        Assert.All(
            expected,
            item => Assert.Equal(item.Value, (int)item.Key));
    }

    private static ComUnit_ScanSignal CreateUnit(
        LegacyPlcSimulator client,
        ComUnit_ScanSignalOptions options,
        TimeProvider? timeProvider = null)
        => new(client, options, timeProvider);
}

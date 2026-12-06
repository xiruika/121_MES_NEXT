using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ComUnitUnloadReportTests
{
    [Fact]
    public void Addresses_PreserveLegacySlotsAndDirections()
    {
        var options = CreateOptions();
        var unit = CreateUnit(
            new LegacyPlcSimulator(),
            options,
            new ManualTimeProvider());

        Assert.Equal(
            [
                "Address_Unload",
                "Address_Code",
                "Address_Qty",
                "Address_FeedType",
                "Address_UnloadResult"
            ],
            unit.Addresses.Select(address => address.Name));
        Assert.Equal(
            [
                ComUnitAddressAccess.ReadWrite,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Write
            ],
            unit.Addresses.Select(address => address.Access));
        Assert.All(
            unit.Addresses,
            address => Assert.True(address.IsConfigured));
    }

    [Fact]
    public async Task Execute_ReadsCodeQuantityThenFeedTypeAndPublishesTypeZero()
    {
        var options = CreateOptions();
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Address_Unload!, 1);
        client.SetReadValue(options.Address_Code!, "MATERIAL-001");
        client.SetReadValue(options.Address_Qty!, 12345);
        client.SetReadValue(
            options.Address_FeedType!,
            (int)EScanType.C_Sepa);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());
        var received = new List<EquipUnloadData>();
        unit.UnloadSignalReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                $"read:{options.Address_Unload!.AddrLabel}",
                $"write:{options.Address_Unload.AddrLabel}=0",
                $"read:{options.Address_Code!.AddrLabel}",
                $"read:{options.Address_Qty!.AddrLabel}",
                $"read:{options.Address_FeedType!.AddrLabel}"
            ],
            client.Operations);
        var data = Assert.Single(received);
        Assert.Equal(0, data.DataType);
        Assert.Equal("MATERIAL-001", data.Code);
        Assert.Equal("12345", data.Qty);
        Assert.Equal(EScanType.C_Sepa, data.ScanType);
    }

    [Fact]
    public async Task Execute_ResetCanBeDisabledWithoutChangingReads()
    {
        var options = CreateOptions(isResetUnload: false);
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Address_Unload!, 1);
        client.SetReadValue(options.Address_Code!, "CODE");
        client.SetReadValue(options.Address_Qty!, 1);
        client.SetReadValue(options.Address_FeedType!, 2);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());
        var received = 0;
        unit.UnloadSignalReceived += _ => received++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(1, received);
        Assert.DoesNotContain(
            client.Operations,
            operation => operation.StartsWith("write:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Execute_ResetWriteFailureCanBeOverwrittenByReads()
    {
        var options = CreateOptions();
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Address_Unload!, 1);
        client.SetReadValue(options.Address_Code!, "CODE");
        client.SetReadValue(options.Address_Qty!, 10);
        client.SetReadValue(options.Address_FeedType!, 2);
        client.FailWrite(options.Address_Unload!);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());
        var received = 0;
        unit.UnloadSignalReceived += _ => received++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(1, received);
    }

    [Fact]
    public async Task Execute_CodeReadFailureStillReadsQtyAndFeedType()
    {
        var options = CreateOptions();
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Address_Unload!, 1);
        client.FailRead(options.Address_Code!);
        client.SetReadValue(options.Address_Qty!, 10);
        client.SetReadValue(options.Address_FeedType!, 2);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());
        var received = 0;
        unit.UnloadSignalReceived += _ => received++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(0, received);
        Assert.Equal(
            [
                $"read:{options.Address_Unload!.AddrLabel}",
                $"write:{options.Address_Unload.AddrLabel}=0",
                $"read:{options.Address_Code!.AddrLabel}",
                $"read:{options.Address_Qty!.AddrLabel}",
                $"read:{options.Address_FeedType!.AddrLabel}"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Execute_TriggerReadFailureKeepsLegacyInitialTrue()
    {
        var options = CreateOptions();
        var client = new LegacyPlcSimulator();
        client.FailRead(options.Address_Unload!);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(
            [$"read:{options.Address_Unload!.AddrLabel}"],
            client.Operations);
    }

    [Fact]
    public async Task Execute_InvalidFeedTypeMarksUnitFaulted()
    {
        var options = CreateOptions();
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Address_Unload!, 1);
        client.SetReadValue(options.Address_Code!, "CODE");
        client.SetReadValue(options.Address_Qty!, 1);
        client.SetReadValue(options.Address_FeedType!, "NOT-A-TYPE");
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        var exception = await Record.ExceptionAsync(
            () => unit.ExecuteAsync(CancellationToken.None).AsTask());

        Assert.True(
            exception is FormatException,
            $"state={unit.State}; exception={exception?.GetType().FullName}; "
            + $"operations={string.Join("|", client.Operations)}");
        Assert.Equal(ComUnitRuntimeState.Faulted, unit.State);
    }

    [Fact]
    public async Task Execute_UnconfiguredLegacyInstanceReturnsTrueWithoutIo()
    {
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_UnloadReportOptions(),
            new ManualTimeProvider());

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    [Fact]
    public async Task Write_WritesRawUnloadResultWhenEnabled()
    {
        var options = CreateOptions(isSendUnloadResult: true);
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        Assert.True(
            await unit.WriteAsync(
                "2",
                null,
                CancellationToken.None));
        Assert.Equal(
            [$"write:{options.Address_UnloadResult!.AddrLabel}=2"],
            client.Operations);
    }

    [Fact]
    public async Task Write_MissingResultOrAddressFollowsLegacyReturn()
    {
        var disabled = CreateOptions(isSendUnloadResult: false);
        var disabledUnit = CreateUnit(
            new LegacyPlcSimulator(),
            disabled,
            new ManualTimeProvider());
        Assert.True(
            await disabledUnit.WriteAsync(
                "2",
                null,
                CancellationToken.None));

        var missingResult = CreateOptions(isSendUnloadResult: true);
        var missingUnit = CreateUnit(
            new LegacyPlcSimulator(),
            missingResult,
            new ManualTimeProvider());
        Assert.False(
            await missingUnit.WriteAsync(
                string.Empty,
                null,
                CancellationToken.None));

        var missingAddressOptions = new ComUnit_UnloadReportOptions
        {
            Key = "unload.synthetic",
            Name = "设备下料",
            IsSendUnloadResult = true
        };
        var missingAddressUnit = CreateUnit(
            new LegacyPlcSimulator(),
            missingAddressOptions,
            new ManualTimeProvider());
        Assert.False(
            await missingAddressUnit.WriteAsync(
                "1",
                null,
                CancellationToken.None));
    }

    private static ComUnit_UnloadReportOptions CreateOptions(
        bool isResetUnload = true,
        bool isSendUnloadResult = false)
        => new()
        {
            Key = "unload.synthetic",
            Name = "设备下料",
            Address_Unload =
                SimulatedAddress.Create("test.unload.trigger"),
            Address_Code =
                SimulatedAddress.Create("test.unload.code"),
            Address_Qty =
                SimulatedAddress.Create("test.unload.qty"),
            Address_FeedType =
                SimulatedAddress.Create("test.unload.type"),
            IsResetUnload = isResetUnload,
            IsSendUnloadResult = isSendUnloadResult,
            Address_UnloadResult =
                SimulatedAddress.Create("test.unload.result")
        };

    private static ComUnit_UnloadReport CreateUnit(
        IPlcClient client,
        ComUnit_UnloadReportOptions options,
        TimeProvider? timeProvider = null)
        => new(client, options, timeProvider);
}

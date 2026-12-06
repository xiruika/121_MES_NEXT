using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ComUnitCompRemovalTests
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
                "Address_Removal",
                "Address_Code",
                "Address_State",
                "Address_FeedType",
                "Address_RemovalResult"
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
    public async Task Execute_ReadsCodeStateThenFeedTypeAndPublishesTypeOne()
    {
        var options = CreateOptions();
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Address_Removal!, 1);
        client.SetReadValue(options.Address_Code!, "COMPONENT-001");
        client.SetReadValue(options.Address_State!, 42);
        client.SetReadValue(
            options.Address_FeedType!,
            (int)EScanType.AnoTabCut);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());
        var received = new List<EquipUnloadData>();
        unit.UnloadSignalReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                $"read:{options.Address_Removal!.AddrLabel}",
                $"write:{options.Address_Removal.AddrLabel}=0",
                $"read:{options.Address_Code!.AddrLabel}",
                $"read:{options.Address_State!.AddrLabel}",
                $"read:{options.Address_FeedType!.AddrLabel}"
            ],
            client.Operations);
        var data = Assert.Single(received);
        Assert.Equal(1, data.DataType);
        Assert.Equal("COMPONENT-001", data.Code);
        Assert.Equal("42", data.Qty);
        Assert.Equal(EScanType.AnoTabCut, data.ScanType);
    }

    [Fact]
    public async Task Execute_ResetCanBeDisabled()
    {
        var options = CreateOptions(isResetRemoval: false);
        var client = new LegacyPlcSimulator();
        SetData(client, options);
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
        SetData(client, options);
        client.FailWrite(options.Address_Removal!);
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
    public async Task Execute_CodeReadFailureStillReadsStateAndFeedType()
    {
        var options = CreateOptions();
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Address_Removal!, 1);
        client.FailRead(options.Address_Code!);
        client.SetReadValue(options.Address_State!, 42);
        client.SetReadValue(options.Address_FeedType!, -2);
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
                $"read:{options.Address_Removal!.AddrLabel}",
                $"write:{options.Address_Removal.AddrLabel}=0",
                $"read:{options.Address_Code!.AddrLabel}",
                $"read:{options.Address_State!.AddrLabel}",
                $"read:{options.Address_FeedType!.AddrLabel}"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Execute_TriggerReadFailureKeepsLegacyInitialTrue()
    {
        var options = CreateOptions();
        var client = new LegacyPlcSimulator();
        client.FailRead(options.Address_Removal!);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(
            [$"read:{options.Address_Removal!.AddrLabel}"],
            client.Operations);
    }

    [Fact]
    public async Task Execute_InvalidFeedTypeMarksUnitFaulted()
    {
        var options = CreateOptions();
        var client = new LegacyPlcSimulator();
        SetData(client, options);
        client.SetReadValue(
            options.Address_FeedType!,
            "NOT-A-TYPE");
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
            new ComUnit_CompRemovalOptions(),
            new ManualTimeProvider());

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    [Fact]
    public async Task Write_WritesRawRemovalResultWhenEnabled()
    {
        var options = CreateOptions(isSendRemovalResult: true);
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
            [$"write:{options.Address_RemovalResult!.AddrLabel}=2"],
            client.Operations);
    }

    [Fact]
    public async Task Write_MissingResultOrAddressFollowsLegacyReturn()
    {
        var disabled = CreateUnit(
            new LegacyPlcSimulator(),
            CreateOptions(isSendRemovalResult: false),
            new ManualTimeProvider());
        Assert.True(
            await disabled.WriteAsync(
                "2",
                null,
                CancellationToken.None));

        var missingResult = CreateUnit(
            new LegacyPlcSimulator(),
            CreateOptions(isSendRemovalResult: true),
            new ManualTimeProvider());
        Assert.False(
            await missingResult.WriteAsync(
                string.Empty,
                null,
                CancellationToken.None));

        var missingAddress = CreateUnit(
            new LegacyPlcSimulator(),
            new ComUnit_CompRemovalOptions
            {
                Key = "removal.synthetic",
                Name = "零部件下机",
                IsSendRemovalResult = true
            },
            new ManualTimeProvider());
        Assert.False(
            await missingAddress.WriteAsync(
                "1",
                null,
                CancellationToken.None));
    }

    private static void SetData(
        LegacyPlcSimulator client,
        ComUnit_CompRemovalOptions options)
    {
        client.SetReadValue(options.Address_Removal!, 1);
        client.SetReadValue(options.Address_Code!, "COMPONENT-001");
        client.SetReadValue(options.Address_State!, 42);
        client.SetReadValue(
            options.Address_FeedType!,
            (int)EScanType.AnoTabCut);
    }

    private static ComUnit_CompRemovalOptions CreateOptions(
        bool isResetRemoval = true,
        bool isSendRemovalResult = false)
        => new()
        {
            Key = "removal.synthetic",
            Name = "零部件下机",
            Address_Removal =
                SimulatedAddress.Create("test.removal.trigger"),
            Address_Code =
                SimulatedAddress.Create("test.removal.code"),
            Address_State =
                SimulatedAddress.Create("test.removal.state"),
            Address_FeedType =
                SimulatedAddress.Create("test.removal.type"),
            IsResetRemoval = isResetRemoval,
            IsSendRemovalResult = isSendRemovalResult,
            Address_RemovalResult =
                SimulatedAddress.Create("test.removal.result")
        };

    private static ComUnit_CompRemoval CreateUnit(
        IPlcClient client,
        ComUnit_CompRemovalOptions options,
        TimeProvider? timeProvider = null)
        => new(client, options, timeProvider);
}

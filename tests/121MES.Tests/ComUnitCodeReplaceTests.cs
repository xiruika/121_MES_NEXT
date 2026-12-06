using System.Globalization;
using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ComUnitCodeReplaceTests
{
    [Fact]
    public void Snapshot_PreservesAllNineAddressesAndDirections()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions();
        var unit = CreateUnit(
            new LegacyPlcSimulator(),
            options,
            new ManualTimeProvider());
        var snapshot = LegacyPlcConfigurationSnapshot.CodeReplace;

        Assert.Equal(
            [
                "Addr_TriggerReadData",
                "Addr_ReadCodeData",
                "Addr_ReadNumData",
                "Addr_CodeScanTime",
                "Addr_MaterialCode",
                "Addr_MaterialUseQty",
                "Addr_MaterialUseUp",
                "Addr_BatteryNGType",
                "Addr_ReadFinish"
            ],
            unit.Addresses.Select(address => address.Name));
        Assert.Equal(
            [
                ComUnitAddressAccess.ReadWrite,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Write
            ],
            unit.Addresses.Select(address => address.Access));
        Assert.Equal(
            [
                snapshot.Address_TriggerReadData,
                snapshot.Address_ReadCodeData,
                snapshot.Address_ReadNumData,
                snapshot.Address_CodeScanTime,
                snapshot.Address_MaterialCode,
                snapshot.Address_MaterialUseQty,
                snapshot.Address_MaterialUseUp,
                snapshot.Address_BatteryNGType,
                snapshot.Address_ReadFinish
            ],
            unit.Addresses.Select(address => address.Address));
        var materialCode = Assert.IsType<PLC.AddrInfo_OMRON_EIP>(
            unit.Addr_MaterialCode);
        var labels = Assert.Single(materialCode.LabelList);
        Assert.Equal(
            Enumerable.Range(1, 7)
                .Select(index =>
                    $"S GXL_MES_DianXinData.S_Data[{index}]"),
            labels);
        Assert.Equal(2, materialCode.AddressType);
        Assert.Equal(1, materialCode.LabelIndex);
        Assert.Equal(7, materialCode.LabelLength);
    }

    [Fact]
    public async Task Execute_FullConfigurationReadsInLegacyOrderAndPublishes()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions();
        var client = new LegacyPlcSimulator();
        SetFullData(client, options);
        var timeProvider = new ManualTimeProvider();
        var unit = CreateUnit(client, options, timeProvider);
        var received = new List<CodeReplaceReceivedData>();
        unit.CodeReplaceReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                $"read:{options.Addr_TriggerReadData!.AddrLabel}",
                $"write:{options.Addr_TriggerReadData.AddrLabel}=0",
                $"read:{options.Addr_ReadCodeData!.AddrLabel}",
                $"read:{options.Addr_ReadNumData!.AddrLabel}",
                $"read:{options.Addr_CodeScanTime!.AddrLabel}",
                $"read:{options.Addr_MaterialCode!.AddrLabel}",
                $"read:{options.Addr_MaterialUseQty!.AddrLabel}",
                $"read:{options.Addr_MaterialUseUp!.AddrLabel}",
                $"read:{options.Addr_BatteryNGType!.AddrLabel}"
            ],
            client.Operations);
        var data = Assert.Single(received);
        Assert.Equal("BATTERY-CODE", data.BatteryCode);
        Assert.Equal("BATTERY-NUM", data.BatteryNum);
        Assert.Equal("2026-12-05 10:00:00", data.CodeScanTime);
        Assert.Equal(["M1", "M2", "M3"], data.MaterialCode!);
        Assert.Equal(
            [12.34, 0.5, 100.0],
            data.MaterialUseQty!.Select(value =>
                double.Parse(value, CultureInfo.CurrentCulture)));
        Assert.Equal(["1", "0", "1"], data.MaterialUseUp!);
        Assert.Equal("2", data.BatteryNGType);
    }

    [Fact]
    public async Task Execute_BaseOnlyConfigurationPublishesNullExtendedData()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions(
                includeExtended: false);
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Addr_TriggerReadData!, 1);
        client.SetReadValue(options.Addr_ReadCodeData!, "CODE");
        client.SetReadValue(options.Addr_ReadNumData!, "NUM");
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());
        var received = new List<CodeReplaceReceivedData>();
        unit.CodeReplaceReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                $"read:{options.Addr_TriggerReadData!.AddrLabel}",
                $"write:{options.Addr_TriggerReadData.AddrLabel}=0",
                $"read:{options.Addr_ReadCodeData!.AddrLabel}",
                $"read:{options.Addr_ReadNumData!.AddrLabel}"
            ],
            client.Operations);
        var data = Assert.Single(received);
        Assert.Null(data.CodeScanTime);
        Assert.Null(data.MaterialCode);
        Assert.Null(data.MaterialUseQty);
        Assert.Null(data.MaterialUseUp);
        Assert.Null(data.BatteryNGType);
    }

    [Fact]
    public async Task Execute_DropsInvalidMaterialQuantityEntriesOnly()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions();
        var client = new LegacyPlcSimulator();
        SetFullData(client, options);
        client.SetReadValue(
            options.Addr_MaterialUseQty!,
            "INVALID",
            50,
            100);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());
        var received = new List<CodeReplaceReceivedData>();
        unit.CodeReplaceReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        var data = Assert.Single(received);
        Assert.Equal(["M2", "M3"], data.MaterialCode!);
        Assert.Equal(["0.5", "1"], data.MaterialUseQty!);
        Assert.Equal(["0", "1"], data.MaterialUseUp!);
    }

    [Fact]
    public async Task Execute_MaterialArrayLengthMismatchKeepsExtendedArraysNull()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions();
        var client = new LegacyPlcSimulator();
        SetFullData(client, options);
        client.SetReadValue(
            options.Addr_MaterialUseQty!,
            new object[] { 1, 2 });
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());
        var received = new List<CodeReplaceReceivedData>();
        unit.CodeReplaceReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        var data = Assert.Single(received);
        Assert.Equal("2026-12-05 10:00:00", data.CodeScanTime);
        Assert.Null(data.MaterialCode);
        Assert.Null(data.MaterialUseQty);
        Assert.Null(data.MaterialUseUp);
        Assert.Equal("2", data.BatteryNGType);
    }

    [Fact]
    public async Task Execute_ResetFailureStopsBeforeCodeRead()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions();
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Addr_TriggerReadData!, 1);
        client.FailWrite(options.Addr_TriggerReadData!);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(
            [
                $"read:{options.Addr_TriggerReadData!.AddrLabel}",
                $"write:{options.Addr_TriggerReadData.AddrLabel}=0"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Execute_CodeReadFailureSkipsRemainingAddresses()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions();
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Addr_TriggerReadData!, 1);
        client.FailRead(options.Addr_ReadCodeData!);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(
            [
                $"read:{options.Addr_TriggerReadData!.AddrLabel}",
                $"write:{options.Addr_TriggerReadData.AddrLabel}=0",
                $"read:{options.Addr_ReadCodeData!.AddrLabel}"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Execute_ExtendedReadFailureStopsFollowingReads()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions();
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Addr_TriggerReadData!, 1);
        client.SetReadValue(options.Addr_ReadCodeData!, "CODE");
        client.SetReadValue(options.Addr_ReadNumData!, "NUM");
        client.SetReadValue(options.Addr_CodeScanTime!, "TIME");
        client.SetReadValue(options.Addr_MaterialCode!, "M1", "M2", "M3");
        client.FailRead(options.Addr_MaterialUseQty!);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());
        var received = 0;
        unit.CodeReplaceReceived += _ => received++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(0, received);
        Assert.DoesNotContain(
            client.Operations,
            operation => operation ==
                $"read:{options.Addr_MaterialUseUp!.AddrLabel}");
        Assert.DoesNotContain(
            client.Operations,
            operation => operation ==
                $"read:{options.Addr_BatteryNGType!.AddrLabel}");
    }

    [Fact]
    public async Task Execute_IsResetFalseReadsWithoutWritingZero()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions(
                isReset: false);
        var client = new LegacyPlcSimulator();
        SetFullData(client, options);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());
        var received = 0;
        unit.CodeReplaceReceived += _ => received++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(1, received);
        Assert.DoesNotContain(
            client.Operations,
            operation => operation.StartsWith("write:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Execute_TriggerZeroReturnsTrueWithoutReads()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions();
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Addr_TriggerReadData!, 0);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(
            [$"read:{options.Addr_TriggerReadData!.AddrLabel}"],
            client.Operations);
    }

    [Fact]
    public async Task Execute_NonIntegerTriggerReturnsFalse()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions();
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Addr_TriggerReadData!, "1");
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(
            [$"read:{options.Addr_TriggerReadData!.AddrLabel}"],
            client.Operations);
    }

    [Fact]
    public async Task Execute_RepeatedTriggersAreNotDeduplicated()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions(
                isReset: false);
        var client = new LegacyPlcSimulator();
        SetFullData(client, options);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());
        var received = 0;
        unit.CodeReplaceReceived += _ => received++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(2, received);
    }

    [Fact]
    public async Task Execute_EmptyBaseAddressesReturnFalseWithoutIo()
    {
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_CodeReplaceOptions(),
            new ManualTimeProvider());

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    [Fact]
    public async Task Write_PreservesRawResultCodesInReadFinishAddress()
    {
        foreach (var result in new[] { "1", "2", "3" })
        {
            var options =
                LegacyPlcConfigurationSnapshot
                    .CreateCodeReplaceOptions();
            var client = new LegacyPlcSimulator();
            var unit = CreateUnit(
                client,
                options,
                new ManualTimeProvider());

            Assert.True(
                await unit.WriteAsync(
                    result,
                    ["ignored"],
                    CancellationToken.None));
            Assert.Equal(
                [$"write:{options.Addr_ReadFinish!.AddrLabel}={result}"],
                client.Operations);
        }
    }

    [Fact]
    public async Task Write_EmptyResultOrMissingAddressKeepsLegacyTrue()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions();
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        Assert.True(
            await unit.WriteAsync(
                string.Empty,
                null,
                CancellationToken.None));
        Assert.Empty(client.Operations);

        var unconfigured = CreateUnit(
            new LegacyPlcSimulator(),
            new ComUnit_CodeReplaceOptions(),
            new ManualTimeProvider());
        Assert.True(
            await unconfigured.WriteAsync(
                "1",
                null,
                CancellationToken.None));
    }

    [Fact]
    public async Task Execute_CommunicationExceptionMarksUnitFaulted()
    {
        var options =
            LegacyPlcConfigurationSnapshot.CreateCodeReplaceOptions();
        var client = new FakePlcClient
        {
            ReadHandler = (_, _) =>
                throw new InvalidOperationException("PLC read failed")
        };
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => unit.ExecuteAsync(CancellationToken.None).AsTask());

        Assert.Equal("PLC read failed", exception.Message);
        Assert.Equal(ComUnitRuntimeState.Faulted, unit.State);
        Assert.Equal(ComUnitOperation.Execute, unit.LastError?.Operation);
    }

    private static ComUnit_CodeReplace CreateUnit(
        IPlcClient client,
        ComUnit_CodeReplaceOptions options,
        TimeProvider? timeProvider = null)
        => new(client, options, timeProvider);

    private static void SetFullData(
        LegacyPlcSimulator client,
        ComUnit_CodeReplaceOptions options)
    {
        client.SetReadValue(options.Addr_TriggerReadData!, 1);
        client.SetReadValue(options.Addr_ReadCodeData!, "BATTERY-CODE");
        client.SetReadValue(options.Addr_ReadNumData!, "BATTERY-NUM");
        client.SetReadValue(
            options.Addr_CodeScanTime!,
            "2026-12-05 10:00:00");
        client.SetReadValue(
            options.Addr_MaterialCode!,
            "M1",
            "M2",
            "M3");
        client.SetReadValue(
            options.Addr_MaterialUseQty!,
            1234,
            50,
            10000);
        client.SetReadValue(
            options.Addr_MaterialUseUp!,
            "1",
            "0",
            "1");
        client.SetReadValue(options.Addr_BatteryNGType!, 2);
    }
}

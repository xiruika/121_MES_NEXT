using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ComUnitCompInstallTests
{
    [Fact]
    public void Snapshot_AllEightInstancesPreserveEveryAddressAndDirection()
    {
        var expectedNames = new[]
        {
            "Address_Acq",
            "Address_Install",
            "Address_ComponentCode",
            "Address_Removal",
            "Address_RemovalCode",
            "Address_RemovalState",
            "Address_RemovalQty",
            "Address_InstallResult",
            "Address_Data",
            "Address_MaxQty",
            "Address_AlertQty",
            "Address_UsedQty",
            "Address_RemovalResult"
        };
        var expectedAccess = new[]
        {
            ComUnitAddressAccess.ReadWrite,
            ComUnitAddressAccess.ReadWrite,
            ComUnitAddressAccess.ReadWrite,
            ComUnitAddressAccess.ReadWrite,
            ComUnitAddressAccess.Read,
            ComUnitAddressAccess.Read,
            ComUnitAddressAccess.ReadWrite,
            ComUnitAddressAccess.Write,
            ComUnitAddressAccess.Write,
            ComUnitAddressAccess.Write,
            ComUnitAddressAccess.Write,
            ComUnitAddressAccess.Write,
            ComUnitAddressAccess.Write
        };

        foreach (var snapshot in
            LegacyPlcConfigurationSnapshot.CompInstallInstances)
        {
            var unit = CreateUnit(
                new LegacyPlcSimulator(),
                CreateOptions(snapshot));

            Assert.Equal(
                expectedNames,
                unit.Addresses.Select(address => address.Name));
            Assert.Equal(
                expectedAccess,
                unit.Addresses.Select(address => address.Access));
            Assert.Equal(
                GetSnapshotAddresses(snapshot),
                unit.Addresses.Select(address => address.Address));
            Assert.Equal(snapshot.ScanType, unit.ScanType);
            Assert.Equal(snapshot.DeviceID, unit.DeviceID);
            Assert.True(unit.IsReset);
            Assert.Equal(
                LegacyPlcConfigurationSnapshot
                    .CompInstallFoolProofTime,
                unit.FoolProofTime);
            Assert.Equal(
                LegacyPlcConfigurationSnapshot.CompInstallCodeLength,
                unit.CodeLength);
            Assert.True(unit.IsSendInstallResult);
            Assert.True(unit.IsSendCode);
            Assert.True(unit.IsSendQty);
            Assert.True(unit.IsSendRemovalResult);
            Assert.Equal(
                LegacyPlcConfigurationSnapshot
                    .UploadToolUsageTimeSpan,
                unit.UploadToolUsageTimeSpan);
        }
    }

    [Fact]
    public async Task Snapshot_EachInstanceReadsActualConfiguredAddresses()
    {
        foreach (var snapshot in
            LegacyPlcConfigurationSnapshot.CompInstallInstances)
        {
            var options = CreateOptions(snapshot);
            var client = new LegacyPlcSimulator();
            client.SetReadValue(options.Address_Acq!, 1);
            client.SetReadValue(options.Address_Install!, 0);
            client.SetReadValue(options.Address_Removal!, 0);
            client.SetReadValue(
                options.Address_ComponentCode!,
                "ABCDE");
            client.SetReadValue(
                options.Address_RemovalCode!,
                "REMOVE");
            client.SetReadValue(
                options.Address_RemovalState!,
                7);
            var timeProvider = new ManualTimeProvider();
            var unit = CreateUnit(client, options, timeProvider);
            var scanSignals = 0;
            var installCodes = 0;
            var unloads = 0;
            unit.ScanSignalReceived += _ => scanSignals++;
            unit.InstallCodeReceived += _ => installCodes++;
            unit.UnloadSignalReceived += _ => unloads++;

            timeProvider.Advance(TimeSpan.FromMilliseconds(5001));
            Assert.True(
                await unit.ExecuteAsync(CancellationToken.None));

            timeProvider.Advance(TimeSpan.FromMilliseconds(5001));
            client.SetReadValue(options.Address_Install!, 1);
            Assert.True(
                await unit.ExecuteAsync(CancellationToken.None));

            client.SetReadValue(options.Address_Install!, 0);
            client.SetReadValue(options.Address_Removal!, 1);
            Assert.True(
                await unit.ExecuteAsync(CancellationToken.None));

            Assert.Equal(1, scanSignals);
            Assert.Equal(1, installCodes);
            Assert.Equal(1, unloads);
            Assert.Equal(
                [
                    $"read:{snapshot.Address_Acq}",
                    $"write:{snapshot.Address_Acq}=0",
                    $"read:{snapshot.Address_Install}",
                    $"read:{snapshot.Address_Removal}",
                    $"read:{snapshot.Address_Acq}",
                    $"read:{snapshot.Address_Install}",
                    $"write:{snapshot.Address_Install}=0",
                    $"read:{snapshot.Address_ComponentCode}",
                    $"read:{snapshot.Address_Removal}",
                    $"read:{snapshot.Address_Acq}",
                    $"read:{snapshot.Address_Install}",
                    $"read:{snapshot.Address_Removal}",
                    $"write:{snapshot.Address_Removal}=0",
                    $"read:{snapshot.Address_RemovalCode}",
                    $"read:{snapshot.Address_RemovalState}"
                ],
                client.Operations);
        }
    }

    [Fact]
    public async Task Snapshot_EachInstanceWritesActualConfiguredAddresses()
    {
        foreach (var snapshot in
            LegacyPlcConfigurationSnapshot.CompInstallInstances)
        {
            var options = CreateOptions(snapshot);
            var client = new LegacyPlcSimulator();
            var unit = CreateUnit(
                client,
                options,
                new ManualTimeProvider());

            Assert.True(
                await unit.WriteAsync(
                    "1",
                    ["100", "90", "10", "CODE"],
                    CancellationToken.None));

            Assert.Equal(
                [
                    $"write:{snapshot.Address_MaxQty}=100",
                    $"write:{snapshot.Address_AlertQty}=90",
                    $"write:{snapshot.Address_UsedQty}=10",
                    $"write:{snapshot.Address_Data}=CODE",
                    $"write:{snapshot.Address_InstallResult}=1",
                    $"write:{snapshot.Address_ComponentCode}="
                ],
                client.Operations);
        }
    }

    [Fact]
    public async Task Execute_InstallResetsThenReadsCodeBeforePublishing()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var options = CreateOptions(snapshot);
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Address_Acq!, 0);
        client.SetReadValue(options.Address_Install!, 1);
        client.SetReadValue(
            options.Address_ComponentCode!,
            "ABCDE");
        var timeProvider = new ManualTimeProvider();
        var unit = CreateUnit(client, options, timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(5001));
        var received = new List<InstallCodeReceivedData>();
        unit.InstallCodeReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                $"read:{snapshot.Address_Acq}",
                $"read:{snapshot.Address_Install}",
                $"write:{snapshot.Address_Install}=0",
                $"read:{snapshot.Address_ComponentCode}",
                $"read:{snapshot.Address_Removal}"
            ],
            client.Operations);
        var data = Assert.Single(received);
        Assert.Equal("ABCDE", data.InstallCode);
        Assert.Equal(snapshot.ScanType, data.ScanType);
    }

    [Fact]
    public async Task Execute_AcqAndInstallShareLegacyFoolProofWindow()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var options = CreateOptions(snapshot);
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Address_Install!, 0);
        client.SetReadValue(
            options.Address_ComponentCode!,
            "ABCDE");
        var timeProvider = new ManualTimeProvider();
        var unit = CreateUnit(client, options, timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(5001));
        var scanSignals = 0;
        var installCodes = 0;
        unit.ScanSignalReceived += _ => scanSignals++;
        unit.InstallCodeReceived += _ => installCodes++;

        client.SetReadValue(options.Address_Acq!, 1);
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(1, scanSignals);
        Assert.Equal(0, installCodes);

        timeProvider.Advance(TimeSpan.FromMilliseconds(100));
        client.SetReadValue(options.Address_Install!, 1);
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(1, scanSignals);
        Assert.Equal(0, installCodes);

        timeProvider.Advance(TimeSpan.FromMilliseconds(5001));
        client.SetReadValue(options.Address_Install!, 1);
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(1, scanSignals);
        Assert.Equal(1, installCodes);
    }

    [Fact]
    public async Task Execute_ShortComponentCodeIsSuppressedAfterReset()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var options = CreateOptions(snapshot);
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Address_Acq!, 0);
        client.SetReadValue(options.Address_Install!, 1);
        client.SetReadValue(
            options.Address_ComponentCode!,
            "1234");
        var timeProvider = new ManualTimeProvider();
        var unit = CreateUnit(client, options, timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(5001));
        var received = 0;
        unit.InstallCodeReceived += _ => received++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(0, received);
        Assert.Contains(
            $"write:{snapshot.Address_Install}=0",
            client.Operations);
        Assert.Contains(
            $"read:{snapshot.Address_ComponentCode}",
            client.Operations);
    }

    [Fact]
    public async Task Execute_RemovalReadsCodeThenStateAndPublishesTypeOne()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var options = CreateOptions(snapshot);
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Address_Acq!, 0);
        client.SetReadValue(options.Address_Install!, 0);
        client.SetReadValue(options.Address_Removal!, 1);
        client.SetReadValue(
            options.Address_RemovalCode!,
            "PART-001");
        client.SetReadValue(
            options.Address_RemovalState!,
            42);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());
        var received = new List<EquipUnloadData>();
        unit.UnloadSignalReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                $"read:{snapshot.Address_Acq}",
                $"read:{snapshot.Address_Install}",
                $"read:{snapshot.Address_Removal}",
                $"write:{snapshot.Address_Removal}=0",
                $"read:{snapshot.Address_RemovalCode}",
                $"read:{snapshot.Address_RemovalState}"
            ],
            client.Operations);
        var data = Assert.Single(received);
        Assert.Equal(1, data.DataType);
        Assert.Equal("PART-001", data.Code);
        Assert.Equal("42", data.Qty);
        Assert.Equal(snapshot.ScanType, data.ScanType);
    }

    [Fact]
    public async Task Execute_ToolingUsageReadsCodeThenQtyAndWritesZero()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var options = CreateOptions(
            snapshot,
            isToolingUsageEnabled: true);
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Address_Acq!, 0);
        client.SetReadValue(options.Address_Install!, 0);
        client.SetReadValue(options.Address_Removal!, 0);
        client.SetReadValue(
            options.Address_RemovalCode!,
            "TOOL-001");
        client.SetReadValue(
            options.Address_RemovalQty!,
            123);
        var timeProvider = new ManualTimeProvider();
        var unit = CreateUnit(client, options, timeProvider);
        timeProvider.Advance(TimeSpan.FromSeconds(3601));
        var received = new List<EquipUnloadData>();
        unit.UnloadSignalReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                $"read:{snapshot.Address_Acq}",
                $"read:{snapshot.Address_Install}",
                $"read:{snapshot.Address_Removal}",
                $"read:{snapshot.Address_RemovalCode}",
                $"read:{snapshot.Address_RemovalQty}",
                $"write:{snapshot.Address_RemovalQty}=0"
            ],
            client.Operations);
        var data = Assert.Single(received);
        Assert.Equal(2, data.DataType);
        Assert.Equal("TOOL-001", data.Code);
        Assert.Equal("123", data.Qty);
    }

    [Fact]
    public async Task Execute_ToolingWriteFailureStillPublishesAndKeepsReturn()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var options = CreateOptions(
            snapshot,
            isToolingUsageEnabled: true);
        var client = new LegacyPlcSimulator();
        client.SetReadValue(options.Address_Acq!, 0);
        client.SetReadValue(options.Address_Install!, 0);
        client.SetReadValue(options.Address_Removal!, 0);
        client.SetReadValue(
            options.Address_RemovalCode!,
            "TOOL-002");
        client.SetReadValue(
            options.Address_RemovalQty!,
            9);
        client.FailWrite(options.Address_RemovalQty!);
        var timeProvider = new ManualTimeProvider();
        var unit = CreateUnit(client, options, timeProvider);
        timeProvider.Advance(TimeSpan.FromSeconds(3601));
        var received = 0;
        unit.UnloadSignalReceived += _ => received++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(1, received);
    }

    [Fact]
    public async Task Execute_ReadFailuresPreserveLegacyInitialTrueReturn()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var options = CreateOptions(snapshot);
        var client = new LegacyPlcSimulator();
        client.FailRead(options.Address_Acq!);
        client.FailRead(options.Address_Install!);
        client.FailRead(options.Address_Removal!);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(
            [
                $"read:{snapshot.Address_Acq}",
                $"read:{snapshot.Address_Install}",
                $"read:{snapshot.Address_Removal}"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Execute_NoConfiguredBranchesReturnsTrueWithoutIo()
    {
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_CompInstallOptions
            {
                Key = "comp.empty",
                Name = "empty"
            },
            new ManualTimeProvider());

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    [Fact]
    public async Task Write_SuccessPreservesLegacyWriteOrderAndClearsCode()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            CreateOptions(snapshot),
            new ManualTimeProvider());

        Assert.True(
            await unit.WriteAsync(
                "1",
                ["100", "90", "10", "CODE-001"],
                CancellationToken.None));

        Assert.Equal(
            [
                $"write:{snapshot.Address_MaxQty}=100",
                $"write:{snapshot.Address_AlertQty}=90",
                $"write:{snapshot.Address_UsedQty}=10",
                $"write:{snapshot.Address_Data}=CODE-001",
                $"write:{snapshot.Address_InstallResult}=1",
                $"write:{snapshot.Address_ComponentCode}="
            ],
            client.Operations);
        Assert.True(unit.IsToolingUsageEnabled);
    }

    [Fact]
    public async Task Write_FailureResultTwoSkipsDataAndPreservesRawCode()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            CreateOptions(snapshot),
            new ManualTimeProvider());

        Assert.True(
            await unit.WriteAsync(
                "2",
                ["100", "90", "10", "CODE-002"],
                CancellationToken.None));

        Assert.Equal(
            [$"write:{snapshot.Address_InstallResult}=2"],
            client.Operations);
        Assert.False(unit.IsToolingUsageEnabled);
        Assert.Empty(client.GetValue(
            LegacyPlcConfigurationSnapshot.CreateAddress(
                snapshot.Address_ComponentCode)));
    }

    [Fact]
    public async Task Write_NullDataWritesRemovalResultUnchanged()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            CreateOptions(snapshot),
            new ManualTimeProvider());

        Assert.True(
            await unit.WriteAsync(
                "2",
                null,
                CancellationToken.None));

        Assert.Equal(
            [$"write:{snapshot.Address_RemovalResult}=2"],
            client.Operations);
    }

    [Fact]
    public async Task Write_UsedQtyFailureSkipsLaterWritesButStillClearsCode()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var options = CreateOptions(snapshot);
        var client = new LegacyPlcSimulator();
        client.FailWrite(options.Address_UsedQty!);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        Assert.False(
            await unit.WriteAsync(
                "1",
                ["100", "90", "10", "CODE-003"],
                CancellationToken.None));

        Assert.Equal(
            [
                $"write:{snapshot.Address_MaxQty}=100",
                $"write:{snapshot.Address_AlertQty}=90",
                $"write:{snapshot.Address_UsedQty}=10",
                $"write:{snapshot.Address_ComponentCode}="
            ],
            client.Operations);
        Assert.True(unit.IsToolingUsageEnabled);
    }

    [Fact]
    public async Task Write_ShortDataStillClearsCodeAndEnablesTooling()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            CreateOptions(snapshot),
            new ManualTimeProvider());

        Assert.False(
            await unit.WriteAsync(
                "1",
                ["100", "90"],
                CancellationToken.None));

        Assert.Equal(
            [$"write:{snapshot.Address_ComponentCode}="],
            client.Operations);
        Assert.True(unit.IsToolingUsageEnabled);
    }

    [Fact]
    public async Task Write_LaterQuantitySuccessMasksEarlierMaxQtyFailure()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var options = CreateOptions(snapshot);
        var client = new LegacyPlcSimulator();
        client.FailWrite(options.Address_MaxQty!);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        Assert.True(
            await unit.WriteAsync(
                "1",
                ["100", "90", "10", "CODE-004"],
                CancellationToken.None));

        Assert.Equal(
            [
                $"write:{snapshot.Address_MaxQty}=100",
                $"write:{snapshot.Address_AlertQty}=90",
                $"write:{snapshot.Address_UsedQty}=10",
                $"write:{snapshot.Address_Data}=CODE-004",
                $"write:{snapshot.Address_InstallResult}=1",
                $"write:{snapshot.Address_ComponentCode}="
            ],
            client.Operations);
    }

    [Fact]
    public async Task Write_ComponentCodeClearFailureDoesNotChangeResult()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var options = CreateOptions(snapshot);
        var client = new LegacyPlcSimulator();
        client.FailWrite(options.Address_ComponentCode!);
        var unit = CreateUnit(
            client,
            options,
            new ManualTimeProvider());

        Assert.True(
            await unit.WriteAsync(
                "1",
                ["100", "90", "10", "CODE-005"],
                CancellationToken.None));

        Assert.Equal(
            [
                $"write:{snapshot.Address_MaxQty}=100",
                $"write:{snapshot.Address_AlertQty}=90",
                $"write:{snapshot.Address_UsedQty}=10",
                $"write:{snapshot.Address_Data}=CODE-005",
                $"write:{snapshot.Address_InstallResult}=1",
                $"write:{snapshot.Address_ComponentCode}="
            ],
            client.Operations);
    }

    [Fact]
    public async Task Execute_CommunicationExceptionMarksUnitFaulted()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var options = CreateOptions(snapshot);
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

    private static ComUnit_CompInstall CreateUnit(
        IPlcClient client,
        ComUnit_CompInstallOptions options,
        TimeProvider? timeProvider = null)
        => new(client, options, timeProvider);

    private static ComUnit_CompInstallOptions CreateOptions(
        LegacyCompInstallSnapshot snapshot,
        bool isToolingUsageEnabled = false)
        => new()
        {
            Key = $"compInstall.{snapshot.Order}",
            Name = snapshot.Name,
            Address_Acq =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_Acq),
            Address_Install =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_Install),
            Address_ComponentCode =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_ComponentCode),
            Address_Removal =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_Removal),
            Address_RemovalCode =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_RemovalCode),
            Address_RemovalState =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_RemovalState),
            Address_RemovalQty =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_RemovalQty),
            IsReset = true,
            FoolProofTime =
                LegacyPlcConfigurationSnapshot
                    .CompInstallFoolProofTime,
            DeviceID = snapshot.DeviceID,
            ScanType = snapshot.ScanType,
            CodeLength =
                LegacyPlcConfigurationSnapshot.CompInstallCodeLength,
            IsSendInstallResult = true,
            Address_InstallResult =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_InstallResult),
            IsSendCode = true,
            Address_Data =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_Data),
            IsSendQty = true,
            Address_MaxQty =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_MaxQty),
            Address_AlertQty =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_AlertQty),
            Address_UsedQty =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_UsedQty),
            IsSendRemovalResult = true,
            Address_RemovalResult =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_RemovalResult),
            IsToolingUsageEnabled = isToolingUsageEnabled,
            UploadToolUsageTimeSpan =
                LegacyPlcConfigurationSnapshot
                    .UploadToolUsageTimeSpan
        };

    private static string?[] GetSnapshotAddresses(
        LegacyCompInstallSnapshot snapshot)
        =>
        [
            snapshot.Address_Acq,
            snapshot.Address_Install,
            snapshot.Address_ComponentCode,
            snapshot.Address_Removal,
            snapshot.Address_RemovalCode,
            snapshot.Address_RemovalState,
            snapshot.Address_RemovalQty,
            snapshot.Address_InstallResult,
            snapshot.Address_Data,
            snapshot.Address_MaxQty,
            snapshot.Address_AlertQty,
            snapshot.Address_UsedQty,
            snapshot.Address_RemovalResult
        ];
}

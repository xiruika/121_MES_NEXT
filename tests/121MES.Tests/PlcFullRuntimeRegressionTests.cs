using System.Reflection;
using Mes121.App.Services;
using Mes121.App.Services.Plugins;
using Mes121.DevicePlugin.Plc;
using PLC;
using Xunit;

namespace Mes121.Tests;

public sealed class PlcFullRuntimeRegressionTests
{
    [Fact]
    public async Task S0Snapshot_AssemblesTwoPortsWithExact38UnitOrderAnd579Labels()
    {
        var configuration =
            LegacyPlcConfigurationSnapshot.CreateS0PluginOptions();
        var clientFactory = new LegacyPortClientFactory();
        var logService = new RecordingLogService();
        await using var portManager =
            new PlcRuntimeFactory(
                    clientFactory,
                    logService,
                    new ManualTimeProvider())
                .Create(configuration);

        var signalPort = portManager.GetPort("Com_Signal");
        var mesPort = portManager.GetPort("Com_Mes");

        Assert.Equal(2, portManager.GetStates().Count);
        Assert.Equal(2, clientFactory.CreatedClients.Count);
        Assert.Equal(
            ["Com_Signal", "Com_Mes"],
            clientFactory.CreatedClients.Keys);
        Assert.Equal(PlcPortKind.Signal, signalPort.Kind);
        Assert.Equal(PlcPortKind.Mes, mesPort.Kind);
        Assert.Equal(30, signalPort.CommunicationUnits.Count);
        Assert.Equal(8, mesPort.CommunicationUnits.Count);
        Assert.Equal(
            CreateExpectedSignalUnitTypes(),
            signalPort.CommunicationUnits
                .Select(unit => unit.GetType())
                .ToArray());
        Assert.Equal(
            CreateExpectedMesUnitTypes(),
            mesPort.CommunicationUnits
                .Select(unit => unit.GetType())
                .ToArray());

        var allUnits = signalPort.CommunicationUnits
            .Concat(mesPort.CommunicationUnits)
            .ToArray();
        Assert.Equal(
            38,
            allUnits.Select(unit => unit.Key).Distinct().Count());
        Assert.DoesNotContain(
            allUnits,
            unit => unit is ComUnit_UnloadReport
                or ComUnit_CompRemoval);

        foreach (var unit in allUnits)
        {
            Assert.Equal(
                GetExpectedAddressSlotNames(unit.GetType()),
                unit.Addresses.Select(address => address.Name));
        }

        var allAddresses = GetConfiguredAddresses(configuration)
            .ToArray();
        var leafLabels = allAddresses
            .SelectMany(GetLeafLabels)
            .ToArray();
        Assert.Equal(579, leafLabels.Length);
        Assert.Equal(579, leafLabels.Distinct().Count());
        Assert.DoesNotContain(
            leafLabels,
            label => label.StartsWith(
                "TEST.",
                StringComparison.Ordinal));

        var actualAddressLabels = allUnits
            .SelectMany(unit => unit.Addresses)
            .Where(address => address.IsConfigured)
            .Select(address => address.Address!)
            .OrderBy(label => label, StringComparer.Ordinal)
            .ToArray();
        var expectedAddressLabels = allAddresses
            .Select(address => address.AddrLabel)
            .Where(label => !string.IsNullOrEmpty(label))
            .OrderBy(label => label, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expectedAddressLabels, actualAddressLabels);
    }

    [Fact]
    public async Task S0Runtime_ExecutesFullOrderParallelFifoFailureAndReconnect()
    {
        var configuration =
            LegacyPlcConfigurationSnapshot.CreateS0PluginOptions();
        var clientFactory = new LegacyPortClientFactory();
        var timeProvider = new ManualTimeProvider();
        await using var manager =
            new PlcRuntimeFactory(
                    clientFactory,
                    new RecordingLogService(),
                    timeProvider)
                .Create(configuration);
        var signalPort = manager.GetPort("Com_Signal");
        var mesPort = manager.GetPort("Com_Mes");
        var signalClient =
            clientFactory.GetClient("Com_Signal");
        var mesClient = clientFactory.GetClient("Com_Mes");
        PrimeClient(signalClient, configuration.SignalPort!);
        PrimeClient(mesClient, configuration.MesPort!);
        signalClient.IsConnected = false;
        mesClient.IsConnected = false;

        var connections = await Task.WhenAll(
            signalPort.ConnectAsync(CancellationToken.None),
            mesPort.ConnectAsync(CancellationToken.None));

        Assert.All(connections, Assert.True);
        Assert.Equal(1, signalClient.ConnectCount);
        Assert.Equal(1, mesClient.ConnectCount);
        Assert.Equal(
            PlcConnectionState.Connected,
            signalPort.State);
        Assert.Equal(
            PlcConnectionState.Connected,
            mesPort.State);

        timeProvider.Advance(TimeSpan.FromMilliseconds(251));
        await Task.WhenAll(
            signalPort.ProcessCycleAsync(CancellationToken.None),
            mesPort.ProcessCycleAsync(CancellationToken.None));

        Assert.Equal(
            CreateExpectedSignalOperations(configuration),
            signalClient.Operations);
        Assert.Equal(
            CreateExpectedMesOperations(configuration),
            mesClient.Operations);
        Assert.Equal(30, signalPort.ExecuteSuccessCount);
        Assert.Equal(8, mesPort.ExecuteSuccessCount);

        signalClient.IsConnected = false;
        await signalPort.ProcessCycleAsync(CancellationToken.None);
        Assert.Equal(
            PlcConnectionState.Disconnected,
            signalPort.State);

        timeProvider.Advance(PlcLegacyTiming.ReconnectInterval);
        await signalPort.ProcessCycleAsync(CancellationToken.None);

        Assert.True(signalClient.IsConnected);
        Assert.Equal(1, signalClient.ReconnectCount);
        Assert.Equal(
            PlcConnectionState.Connected,
            signalPort.State);

        var failingScan = signalPort.CommunicationUnits
            .OfType<ComUnit_ScanSignal>()
            .First();
        signalClient.SetReadValue(
            failingScan.Address_Acq!,
            1);
        signalClient.FailWrite(failingScan.Address_Acq!);
        signalClient.ClearOperations();
        await signalPort.ProcessCycleAsync(CancellationToken.None);

        Assert.Contains(
            signalPort.RecentFailures,
            failure =>
                failure.Operation == ComUnitOperation.Execute
                && failure.UnitKey == failingScan.Key);
        Assert.Contains(
            signalClient.Operations,
            operation => operation.StartsWith(
                "read:AMQ_MES[",
                StringComparison.Ordinal));
        signalClient.ClearWriteFailure(failingScan.Address_Acq!);

        var compInstall = signalPort.CommunicationUnits
            .OfType<ComUnit_CompInstall>()
            .First();
        var obtainProcPar = signalPort.CommunicationUnits
            .OfType<ComUnit_ObtainProcPar>()
            .Single();
        var completedWrites = new List<PlcPortWriteResult>();
        signalPort.WriteCompleted += completedWrites.Add;
        signalClient.ClearOperations();
        signalPort.QueueWrite(
            compInstall,
            "2",
            data: null);
        signalPort.QueueWrite(
            obtainProcPar,
            string.Empty,
            ["7", "8", "9", "10", "11", "12", "13"]);

        await signalPort.ProcessCycleAsync(CancellationToken.None);

        Assert.Equal(2, completedWrites.Count);
        Assert.All(
            completedWrites,
            result => Assert.True(result.Succeeded));
        var signalOperations = signalClient.Operations;
        Assert.Equal(
            [
                $"write:{compInstall.Address_RemovalResult!.AddrLabel}=2",
                $"write:{obtainProcPar.Address_ObtainPar!.AddrLabel}="
                    + "7,8,9,10,11,12,13"
            ],
            signalOperations
                .Skip(signalOperations.Count - 2)
                .ToArray());

        signalClient.FailWrite(obtainProcPar.Address_ObtainPar!);
        signalPort.QueueWrite(
            obtainProcPar,
            string.Empty,
            ["1", "2"]);

        await signalPort.ProcessCycleAsync(CancellationToken.None);

        var failedWrite = signalPort.RecentWriteResults[^1];
        Assert.False(failedWrite.Succeeded);
        Assert.Equal(obtainProcPar.Key, failedWrite.UnitKey);
        Assert.Equal(
            ["1", "2"],
            failedWrite.Data);
        Assert.True(signalPort.WriteFailureCount >= 1);
        signalClient.ClearWriteFailure(
            obtainProcPar.Address_ObtainPar!);

        await manager.DisposeAsync();

        Assert.Equal(1, signalClient.DisposeCount);
        Assert.Equal(1, mesClient.DisposeCount);
        Assert.Equal(0, signalClient.MessageSubscriberCount);
        Assert.Equal(0, mesClient.MessageSubscriberCount);
    }

    [Fact]
    public async Task S0Runtime_ReadAndWriteExceptionsAreObservable()
    {
        var configuration =
            LegacyPlcConfigurationSnapshot.CreateS0PluginOptions();
        var clientFactory = new LegacyPortClientFactory();
        var timeProvider = new ManualTimeProvider();
        await using var manager =
            new PlcRuntimeFactory(
                    clientFactory,
                    new RecordingLogService(),
                    timeProvider)
                .Create(configuration);
        var signalPort = manager.GetPort("Com_Signal");
        var mesPort = manager.GetPort("Com_Mes");
        var signalClient =
            clientFactory.GetClient("Com_Signal");
        var mesClient = clientFactory.GetClient("Com_Mes");
        PrimeClient(signalClient, configuration.SignalPort!);
        PrimeClient(mesClient, configuration.MesPort!);

        Assert.True(
            await signalPort.ConnectAsync(
                CancellationToken.None));
        Assert.True(
            await mesPort.ConnectAsync(
                CancellationToken.None));

        var acqSignal = signalPort.CommunicationUnits
            .OfType<ComUnit_AcqSignal>()
            .Single();
        var readException =
            new InvalidOperationException("S0 read failure");
        signalClient.ThrowNextRead(
            acqSignal.Address_Acq!,
            readException);

        var thrownRead = await Assert.ThrowsAsync<
            InvalidOperationException>(
                () => signalPort.ProcessCycleAsync(
                    CancellationToken.None));

        Assert.Same(readException, thrownRead);
        Assert.Contains(
            signalPort.RecentFailures,
            failure =>
                failure.UnitKey == acqSignal.Key
                && ReferenceEquals(
                    failure.Exception,
                    readException));

        var equipState = mesPort.CommunicationUnits
            .OfType<ComUnit_EquipState>()
            .Single();
        var equipReadException =
            new InvalidOperationException("S0 equip read failure");
        mesClient.ThrowNextRead(
            equipState.Addr_EquipState!,
            equipReadException);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => mesPort.ProcessCycleAsync(
                CancellationToken.None));
        Assert.Contains(
            mesPort.RecentFailures,
            failure =>
                failure.UnitKey == equipState.Key
                && ReferenceEquals(
                    failure.Exception,
                    equipReadException));

        var obtainProcPar = signalPort.CommunicationUnits
            .OfType<ComUnit_ObtainProcPar>()
            .Single();
        var writeException =
            new InvalidOperationException("S0 write failure");
        signalClient.ThrowNextWrite(
            obtainProcPar.Address_ObtainPar!,
            writeException);
        signalPort.QueueWrite(
            obtainProcPar,
            string.Empty,
            ["1"]);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => signalPort.ProcessCycleAsync(
                CancellationToken.None));

        var failedWrite = signalPort.RecentWriteResults[^1];
        Assert.False(failedWrite.Succeeded);
        Assert.Same(writeException, failedWrite.Exception);
        Assert.Contains(
            signalPort.RecentFailures,
            failure =>
                failure.Operation == ComUnitOperation.Write
                && failure.UnitKey == obtainProcPar.Key
                && ReferenceEquals(
                    failure.Exception,
                    writeException));
    }

    [Fact]
    public async Task S0Snapshot_HeartbeatDisabledRemovesOnlyHeartbeat()
    {
        var configuration =
            LegacyPlcConfigurationSnapshot.CreateS0PluginOptions(
                heartbeatEnabled: false);
        var clientFactory = new LegacyPortClientFactory();
        await using var manager =
            new PlcRuntimeFactory(
                    clientFactory,
                    new RecordingLogService(),
                    new ManualTimeProvider())
                .Create(configuration);
        var signalUnits = manager
            .GetPort("Com_Signal")
            .CommunicationUnits;

        Assert.Equal(29, signalUnits.Count);
        Assert.DoesNotContain(
            signalUnits,
            unit => unit is ComUnit_HeartBeat);
        Assert.IsType<ComUnit_AcqSignal>(signalUnits[0]);
        Assert.Equal(
            CreateExpectedSignalUnitTypes()
                .Skip(1),
            signalUnits.Select(unit => unit.GetType()));
    }

    [Fact]
    public async Task S0PluginLifecycle_StopAndRestartRebuildsAllRuntimeResources()
    {
        var configuration =
            LegacyPlcConfigurationSnapshot.CreateS0PluginOptions();
        var json = PlcConfigurationJson.Serialize(configuration);
        var context = new RecordingDevicePluginContext(
            configurationValues: new Dictionary<string, string>
            {
                [PlcConfigurationService.ConfigurationKey] = json
            });
        var clientFactory = CreateSuccessfulPlcClientFactory();
        var plugin = new PlcPlugin(clientFactory);
        plugin.Initialize(context);
        var manager = new PluginManager(
            new RecordingLogService());
        Assert.True(manager.AddPlugin(plugin));

        Assert.True(await manager.StartPluginAsync(plugin.Id));
        var firstPortManager = Assert.IsType<PlcPortManager>(
            plugin.PortManager);
        var firstClients = clientFactory.CreatedClients.ToArray();
        Assert.Equal(2, firstClients.Length);
        Assert.Equal(2, firstPortManager.ActivePollingTaskCount);
        Assert.Equal(
            38,
            firstPortManager.GetPort("Com_Signal")
                .CommunicationUnits.Count
            + firstPortManager.GetPort("Com_Mes")
                .CommunicationUnits.Count);
        await WaitUntilAsync(
            () => firstClients.Any(client => client.ReadCount > 0));

        Assert.True(await manager.StopPluginAsync(plugin.Id));

        Assert.Null(plugin.PortManager);
        Assert.Equal(0, firstPortManager.ActivePollingTaskCount);
        Assert.All(
            firstClients,
            client =>
            {
                Assert.Equal(1, client.DisposeCount);
                Assert.Equal(0, client.MessageSubscriberCount);
            });

        Assert.True(await manager.StartPluginAsync(plugin.Id));
        var secondPortManager = Assert.IsType<PlcPortManager>(
            plugin.PortManager);
        var allClients = clientFactory.CreatedClients.ToArray();
        Assert.Equal(4, allClients.Length);
        Assert.NotSame(firstPortManager, secondPortManager);
        Assert.Equal(2, secondPortManager.ActivePollingTaskCount);
        Assert.All(
            allClients.Skip(2),
            client => Assert.DoesNotContain(
                client,
                firstClients));

        Assert.True(await manager.StopPluginAsync(plugin.Id));
        Assert.Equal(0, secondPortManager.ActivePollingTaskCount);
        Assert.All(
            allClients,
            client =>
            {
                Assert.Equal(1, client.DisposeCount);
                Assert.Equal(0, client.MessageSubscriberCount);
            });
    }

    private static Type[] CreateExpectedSignalUnitTypes()
    {
        var types = new List<Type>
        {
            typeof(ComUnit_HeartBeat),
            typeof(ComUnit_AcqSignal)
        };
        types.AddRange(
            Enumerable.Repeat(
                typeof(ComUnit_ScanSignal),
                18));
        types.Add(typeof(ComUnit_LimitVerify));
        types.AddRange(
            Enumerable.Repeat(
                typeof(ComUnit_CompInstall),
                8));
        types.Add(typeof(ComUnit_ObtainProcPar));
        return types.ToArray();
    }

    private static Type[] CreateExpectedMesUnitTypes()
    {
        var types = Enumerable
            .Repeat(typeof(ComUnit_ReadMData), 6)
            .ToList();
        types.Add(typeof(ComUnit_CodeReplace));
        types.Add(typeof(ComUnit_EquipState));
        return types.ToArray();
    }

    private static string[] GetExpectedAddressSlotNames(
        Type unitType)
    {
        if (unitType == typeof(ComUnit_HeartBeat))
        {
            return ["Address_Send"];
        }

        if (unitType == typeof(ComUnit_AcqSignal))
        {
            return ["Address_Acq", "Address_Result", "Address_Data"];
        }

        if (unitType == typeof(ComUnit_ScanSignal))
        {
            return
            [
                "Address_Acq",
                "Address_Unload",
                "Address_UnloadCode",
                "Address_UnloadQty",
                "Address_Result",
                "Address_Data",
                "Address_Qty",
                "Address_UnloadResult"
            ];
        }

        if (unitType == typeof(ComUnit_LimitVerify))
        {
            return
            [
                "Address_Verify",
                "Address_Logout",
                "Address_UserID",
                "Address_Result",
                "Address_Limit",
                "Address_UserName"
            ];
        }

        if (unitType == typeof(ComUnit_CompInstall))
        {
            return
            [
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
            ];
        }

        if (unitType == typeof(ComUnit_ObtainProcPar))
        {
            return ["Address_ObtainPar"];
        }

        if (unitType == typeof(ComUnit_ReadMData))
        {
            return
            [
                "Addr_TriggerReadData",
                "Addr_ReadIntData",
                "Addr_ReadStrData"
            ];
        }

        if (unitType == typeof(ComUnit_CodeReplace))
        {
            return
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
            ];
        }

        if (unitType == typeof(ComUnit_EquipState))
        {
            return ["Addr_EquipState"];
        }

        throw new ArgumentOutOfRangeException(
            nameof(unitType),
            unitType,
            "未知 S0 通讯单元类型。");
    }

    private static IEnumerable<AddrInfo> GetConfiguredAddresses(
        PlcPluginOptions configuration)
    {
        var options = new List<object>
        {
            configuration.SignalPort!.HeartBeat,
            configuration.SignalPort.AcqSignal
        };
        options.AddRange(configuration.SignalPort.ScanSignals);
        options.Add(configuration.SignalPort.LimitVerify);
        options.AddRange(configuration.SignalPort.CompInstalls);
        options.Add(configuration.SignalPort.ObtainProcPar);
        options.AddRange(configuration.MesPort!.ReadMDatas);
        options.Add(configuration.MesPort.CodeReplace);
        options.Add(configuration.MesPort.EquipState);

        foreach (var option in options)
        {
            foreach (var property in option
                .GetType()
                .GetProperties(BindingFlags.Instance
                    | BindingFlags.Public))
            {
                if (typeof(AddrInfo).IsAssignableFrom(
                        property.PropertyType)
                    && property.GetValue(option) is AddrInfo address)
                {
                    yield return address;
                }
            }
        }
    }

    private static IEnumerable<string> GetLeafLabels(
        AddrInfo address)
    {
        if (address is not AddrInfo_OMRON_EIP omronAddress)
        {
            if (!string.IsNullOrEmpty(address.AddrLabel))
            {
                yield return address.AddrLabel;
            }

            yield break;
        }

        if (omronAddress.LabelList.Count == 0)
        {
            if (!string.IsNullOrEmpty(omronAddress.AddrLabel))
            {
                yield return omronAddress.AddrLabel;
            }

            yield break;
        }

        foreach (var group in omronAddress.LabelList)
        {
            foreach (var label in group)
            {
                yield return label;
            }
        }
    }

    private static void PrimeClient(
        LegacyPlcSimulator client,
        object portOptions)
    {
        var unitOptions = new List<object>();
        switch (portOptions)
        {
            case PlcSignalPortOptions signal:
                unitOptions.Add(signal.HeartBeat);
                unitOptions.Add(signal.AcqSignal);
                unitOptions.AddRange(signal.ScanSignals);
                unitOptions.Add(signal.LimitVerify);
                unitOptions.AddRange(signal.CompInstalls);
                unitOptions.Add(signal.ObtainProcPar);
                break;
            case PlcMesPortOptions mes:
                unitOptions.AddRange(mes.ReadMDatas);
                unitOptions.Add(mes.CodeReplace);
                unitOptions.Add(mes.EquipState);
                break;
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(portOptions));
        }

        foreach (var option in unitOptions)
        {
            foreach (var property in option
                .GetType()
                .GetProperties(BindingFlags.Instance
                    | BindingFlags.Public))
            {
                if (!typeof(AddrInfo).IsAssignableFrom(
                        property.PropertyType)
                    || property.GetValue(option) is not AddrInfo
                        address
                    || string.IsNullOrEmpty(address.AddrLabel))
                {
                    continue;
                }

                if (address is AddrInfo_OMRON_EIP omronAddress
                    && omronAddress.StorageType
                        == Param_OMRON_EIP.EStorageType.CHAR)
                {
                    client.SetReadValue(address, string.Empty);
                }
                else
                {
                    client.SetReadValue(address, 0);
                }
            }
        }
    }

    private static string[] CreateExpectedSignalOperations(
        PlcPluginOptions configuration)
    {
        var operations = new List<string>
        {
            $"write:{configuration.SignalPort!.HeartBeat.Address_Send!.AddrLabel}=1",
            $"read:{configuration.SignalPort.AcqSignal.Address_Acq!.AddrLabel}"
        };
        foreach (var scan in configuration.SignalPort.ScanSignals)
        {
            operations.Add($"read:{scan.Address_Acq!.AddrLabel}");
            if (!string.IsNullOrEmpty(scan.Address_Unload?.AddrLabel))
            {
                operations.Add(
                    $"read:{scan.Address_Unload.AddrLabel}");
            }
        }

        foreach (var compInstall
            in configuration.SignalPort.CompInstalls)
        {
            operations.Add(
                $"read:{compInstall.Address_Acq!.AddrLabel}");
            operations.Add(
                $"read:{compInstall.Address_Install!.AddrLabel}");
            operations.Add(
                $"read:{compInstall.Address_Removal!.AddrLabel}");
        }

        return operations.ToArray();
    }

    private static string[] CreateExpectedMesOperations(
        PlcPluginOptions configuration)
    {
        var operations = configuration.MesPort!.ReadMDatas
            .Select(unit =>
                $"read:{unit.Addr_TriggerReadData!.AddrLabel}")
            .ToList();
        operations.Add(
            $"read:{configuration.MesPort.CodeReplace.Addr_TriggerReadData!.AddrLabel}");
        operations.Add(
            $"read:{configuration.MesPort.EquipState.Addr_EquipState!.AddrLabel}");
        return operations.ToArray();
    }

    private static FakePlcClientFactory
        CreateSuccessfulPlcClientFactory()
        => new()
        {
            ClientFactoryByPortName = _ => new FakePlcClient
            {
                ReadHandler = static (_, _) =>
                    Task.FromResult(
                        new PlcReadResult(true, [0])),
                WriteHandler = static (_, _, _) =>
                    Task.FromResult(true)
            }
        };

    private static async Task WaitUntilAsync(
        Func<bool> condition)
    {
        var timeoutAt = DateTimeOffset.UtcNow
            + TimeSpan.FromSeconds(3);
        while (!condition())
        {
            if (DateTimeOffset.UtcNow >= timeoutAt)
            {
                throw new TimeoutException(
                    "等待 S0 模拟 PLC 轮询超时。");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(10))
                .ConfigureAwait(false);
        }
    }

    private sealed class LegacyPortClientFactory
        : IPlcClientFactory
    {
        private readonly Dictionary<
            string,
            LegacyPlcSimulator> _clients =
                new(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, LegacyPlcSimulator>
            CreatedClients => _clients;

        public IPlcClient Create(
            string portName,
            PlcConnectionSettings settings)
        {
            var client = new LegacyPlcSimulator();
            _clients.Add(portName, client);
            return client;
        }

        public LegacyPlcSimulator GetClient(string portName)
            => _clients[portName];
    }
}

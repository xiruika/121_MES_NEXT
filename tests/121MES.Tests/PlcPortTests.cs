using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class PlcPortTests
{
    [Theory]
    [InlineData(PlcPortKind.Signal)]
    [InlineData(PlcPortKind.Mes)]
    public async Task ProcessCycle_ExecutesUnitsInOrderThenWritesInFifoOrder(
        PlcPortKind portKind)
    {
        var calls = new List<string>();
        var unitA = new RecordingCommunicationUnit("A", calls);
        var unitB = new RecordingCommunicationUnit("B", calls);
        var unitC = new RecordingCommunicationUnit("C", calls);
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(portKind),
            _ => [unitA, unitB, unitC]);

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        port.QueueWrite(unitA, "first", []);
        port.QueueWrite(unitB, "second", []);

        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Equal(
            [
                "execute:A",
                "execute:B",
                "execute:C",
                "write:A:first",
                "write:B:second"
            ],
            calls);
    }

    [Fact]
    public async Task ProcessCycle_SkipsDisabledUnitsAndPreservesOrder()
    {
        var calls = new List<string>();
        var first = new RecordingCommunicationUnit("First", calls);
        var disabled = new RecordingCommunicationUnit("Disabled", calls)
        {
            IsEnabled = false
        };
        var last = new RecordingCommunicationUnit("Last", calls);
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => [first, disabled, last]);

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Equal(
            ["execute:First", "execute:Last"],
            calls);

        calls.Clear();
        disabled.IsEnabled = true;

        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Equal(
            ["execute:First", "execute:Disabled", "execute:Last"],
            calls);
    }

    [Fact]
    public async Task ProcessCycle_DisabledUnitSkipsQueuedWrite()
    {
        var calls = new List<string>();
        var unit = new RecordingCommunicationUnit("Disabled", calls)
        {
            IsEnabled = false
        };
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => [unit]);

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        port.QueueWrite(unit, "1", ["barcode"]);

        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Empty(calls);
        Assert.Equal(0, port.WriteSuccessCount);
        Assert.Equal(1, port.WriteFailureCount);
        var writeResult = Assert.Single(port.RecentWriteResults);
        Assert.False(writeResult.Succeeded);
        Assert.Equal(unit.Key, writeResult.UnitKey);
        Assert.Equal("1", writeResult.WriteResult);
        Assert.Equal(["barcode"], writeResult.Data);
        Assert.Contains(
            "禁用",
            writeResult.FailureReason,
            StringComparison.Ordinal);
        var failure = Assert.Single(port.RecentFailures);
        Assert.Equal(ComUnitOperation.Write, failure.Operation);
        Assert.Equal(unit.Key, failure.UnitKey);
    }

    [Fact]
    public async Task ProcessCycle_ExecuteFalseRecordsFailureAndContinues()
    {
        var calls = new List<string>();
        var failing = new RecordingCommunicationUnit(
            "Failing",
            calls,
            key: "execute.failing")
        {
            ExecuteResult = false
        };
        var following = new RecordingCommunicationUnit(
            "Following",
            calls);
        var failures = new List<PlcPortOperationFailure>();
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => [failing, following]);
        port.OperationFailed += failures.Add;

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Equal(
            ["execute:Failing", "execute:Following"],
            calls);
        Assert.Equal(1, port.ExecuteFailureCount);
        Assert.Equal(1, port.ExecuteSuccessCount);
        var failure = Assert.Single(failures);
        Assert.Equal(port.Name, failure.PortName);
        Assert.Equal(failing.Key, failure.UnitKey);
        Assert.Equal(ComUnitOperation.Execute, failure.Operation);
        Assert.Contains(
            failing.Key,
            failure.Reason,
            StringComparison.Ordinal);
        Assert.Single(port.RecentFailures);
        Assert.Contains(
            log.ErrorMessages,
            message => message.Contains(
                port.Name,
                StringComparison.Ordinal)
                && message.Contains(
                    failing.Key,
                    StringComparison.Ordinal)
                && message.Contains(
                    nameof(ComUnitOperation.Execute),
                    StringComparison.Ordinal));
    }

    [Fact]
    public async Task ProcessCycle_WriteFalseRecordsRequestAndKeepsFifoOrder()
    {
        var calls = new List<string>();
        var failing = new RecordingCommunicationUnit(
            "WriteFailing",
            calls,
            key: "write.failing")
        {
            WriteResult = false
        };
        var following = new RecordingCommunicationUnit(
            "WriteFollowing",
            calls,
            key: "write.following");
        var completed = new List<PlcPortWriteResult>();
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => [failing, following]);
        port.WriteCompleted += completed.Add;

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        port.QueueWrite(
            failing,
            "2",
            ["100", "CODE"]);
        port.QueueWrite(
            following,
            "1",
            ["200", "NEXT"]);
        var before = DateTimeOffset.UtcNow;

        await port.ProcessCycleAsync(CancellationToken.None);

        var after = DateTimeOffset.UtcNow;
        Assert.Equal(
            [
                "execute:WriteFailing",
                "execute:WriteFollowing",
                "write:WriteFailing:2",
                "write:WriteFollowing:1"
            ],
            calls);
        Assert.Equal(1, port.WriteFailureCount);
        Assert.Equal(1, port.WriteSuccessCount);
        Assert.Equal(2, completed.Count);
        Assert.False(completed[0].Succeeded);
        Assert.True(completed[1].Succeeded);
        Assert.Equal("2", completed[0].WriteResult);
        Assert.Equal(["100", "CODE"], completed[0].Data);
        Assert.InRange(completed[0].OccurredAt, before, after);
        Assert.Equal(
            completed,
            port.RecentWriteResults);
        var failure = Assert.Single(port.RecentFailures);
        Assert.Equal(ComUnitOperation.Write, failure.Operation);
        Assert.Equal(failing.Key, failure.UnitKey);
        Assert.Equal("2", failure.WriteResult);
        Assert.Equal(["100", "CODE"], failure.Data);
        Assert.Contains(
            "write:WriteFailing:2",
            calls);
        Assert.Contains(
            log.ErrorMessages,
            message => message.Contains(
                "写入结果：2",
                StringComparison.Ordinal)
                && message.Contains(
                    "100,CODE",
                    StringComparison.Ordinal));
    }

    [Fact]
    public async Task ProcessCycle_RepeatedSameExecuteFailure_LogsOnceUntilSuccess()
    {
        var calls = new List<string>();
        var unit = new RecordingCommunicationUnit(
            "Throttled",
            calls,
            key: "execute.throttled")
        {
            ExecuteResult = false
        };
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => [unit]);

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        await port.ProcessCycleAsync(CancellationToken.None);
        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Single(
            log.ErrorMessages,
            message => message.Contains(
                unit.Key,
                StringComparison.Ordinal));
        Assert.Equal(2, port.RecentFailures.Count);

        unit.ExecuteResult = true;
        await port.ProcessCycleAsync(CancellationToken.None);
        unit.ExecuteResult = false;
        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Equal(
            2,
            log.ErrorMessages.Count(message =>
                message.Contains(
                    unit.Key,
                    StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ProcessCycle_FailureHistory_IsBoundedAndClearedOnDispose()
    {
        var calls = new List<string>();
        var unit = new RecordingCommunicationUnit(
            "Bounded",
            calls)
        {
            ExecuteResult = false
        };
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => [unit]);

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        for (var index = 0;
             index < PlcPort.MaxTrackedResultCount + 5;
             index++)
        {
            await port.ProcessCycleAsync(CancellationToken.None);
        }

        Assert.Equal(
            PlcPort.MaxTrackedResultCount,
            port.RecentFailures.Count);
        Assert.Equal(
            PlcPort.MaxTrackedResultCount + 5,
            port.ExecuteFailureCount);

        await port.DisposeAsync();

        Assert.Empty(port.RecentFailures);
        Assert.Empty(port.RecentWriteResults);
    }

    [Fact]
    public async Task ProcessCycle_UnitExceptionStopsCurrentCycle()
    {
        var secondExecution = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var throwingUnit = new ThrowOnceCommunicationUnit(secondExecution);
        var calls = new List<string>();
        var followingUnit = new RecordingCommunicationUnit(
            "Following",
            calls);
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => [throwingUnit, followingUnit]);

        Assert.True(await port.ConnectAsync(CancellationToken.None));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => port.ProcessCycleAsync(CancellationToken.None));

        Assert.Empty(calls);
        Assert.Equal(ComUnitRuntimeState.Faulted, throwingUnit.State);

        await port.ProcessCycleAsync(CancellationToken.None);

        await secondExecution.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(["execute:Following"], calls);
    }

    [Fact]
    public async Task RegisterPort_RejectsDuplicateCommunicationUnitKeys()
    {
        var calls = new List<string>();
        var first = new RecordingCommunicationUnit(
            "First",
            calls,
            key: "same");
        var duplicate = new RecordingCommunicationUnit(
            "Duplicate",
            calls,
            key: "same");
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);

        var exception = Assert.Throws<ArgumentException>(
            () => manager.RegisterPort(
                CreateOptions(PlcPortKind.Signal),
                _ => [first, duplicate]));

        Assert.Contains("same", exception.Message, StringComparison.Ordinal);
        Assert.Empty(manager.GetStates());
        Assert.Single(factory.CreatedClients);
        Assert.Equal(1, factory.CreatedClients[0].DisposeCount);
    }

    [Fact]
    public async Task RegisterPort_CreatesDistinctClientForEachPort()
    {
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        IPlcClient? firstFactoryClient = null;
        IPlcClient? secondFactoryClient = null;

        manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Signal,
                name: "SignalPort"),
            client =>
            {
                firstFactoryClient = client;
                return [];
            });
        manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Mes,
                name: "MesPort"),
            client =>
            {
                secondFactoryClient = client;
                return [];
            });

        Assert.Equal(2, factory.CreatedClients.Count);
        Assert.Same(factory.CreatedClients[0], firstFactoryClient);
        Assert.Same(factory.CreatedClients[1], secondFactoryClient);
        Assert.NotSame(firstFactoryClient, secondFactoryClient);
    }

    [Fact]
    public async Task PollingAndReconnect_ReuseSingleClientForPort()
    {
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var unit = new CountingCommunicationUnit();
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => [unit]);

        var client = Assert.Single(factory.CreatedClients);
        Assert.True(await port.ConnectAsync(CancellationToken.None));
        await port.ProcessCycleAsync(CancellationToken.None);
        await port.ProcessCycleAsync(CancellationToken.None);
        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Single(factory.CreatedClients);
        Assert.Same(client, factory.LastClient);

        client.IsConnected = false;
        Assert.True(await port.ReconnectAsync(CancellationToken.None));
        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Single(factory.CreatedClients);
        Assert.Same(client, factory.LastClient);
        Assert.Equal(1, client.ReconnectCount);
    }

    [Fact]
    public async Task Dispose_OnePortDoesNotAffectOtherPortClient()
    {
        IPlcClient? firstPortClient = null;
        IPlcClient? secondPortClient = null;
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var firstPort = manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Signal,
                name: "SignalPort"),
            client =>
            {
                firstPortClient = client;
                return
                [
                    new ComUnit_AcqSignal(
                        client,
                        new ComUnit_AcqSignalOptions
                        {
                            Key = "acq.first",
                            Address_Acq =
                                SimulatedAddress.Create(
                                    "isolation.first")
                        })
                ];
            });
        var secondPort = manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Mes,
                name: "MesPort"),
            client =>
            {
                secondPortClient = client;
                return
                [
                    new ComUnit_AcqSignal(
                        client,
                        new ComUnit_AcqSignalOptions
                        {
                            Key = "acq.second",
                            Address_Acq =
                                SimulatedAddress.Create(
                                    "isolation.second")
                        })
                ];
            });
        var firstClient = Assert.IsType<FakePlcClient>(
            firstPortClient);
        var secondClient = Assert.IsType<FakePlcClient>(
            secondPortClient);

        Assert.NotSame(firstClient, secondClient);
        Assert.True(await firstPort.ConnectAsync(
            CancellationToken.None));
        Assert.True(await secondPort.ConnectAsync(
            CancellationToken.None));
        await firstPort.ProcessCycleAsync(CancellationToken.None);
        await secondPort.ProcessCycleAsync(CancellationToken.None);

        await firstPort.DisposeAsync();

        Assert.Equal(1, firstClient.DisposeCount);
        Assert.Equal(0, secondClient.DisposeCount);

        var readsBefore = secondClient.ReadCount;
        await secondPort.ProcessCycleAsync(CancellationToken.None);

        Assert.True(secondClient.ReadCount > readsBefore);
        Assert.Equal(0, secondClient.DisposeCount);
    }

    [Fact]
    public async Task RegisterPort_WhenFactoryThrows_DisposesClientAndReleasesName()
    {
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);

        Assert.Throws<InvalidOperationException>(
            () => manager.RegisterPort(
                CreateOptions(PlcPortKind.Signal),
                _ => throw new InvalidOperationException(
                    "模拟通讯单元创建失败")));

        var failedClient = Assert.Single(factory.CreatedClients);
        Assert.Equal(1, failedClient.DisposeCount);
        Assert.Empty(manager.GetStates());

        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => []);

        Assert.Same(port, manager.GetPort("SignalPort"));
        Assert.Equal(2, factory.CreatedClients.Count);
    }

    [Fact]
    public async Task Dispose_AfterStop_DisposesSharedClientExactlyOnce()
    {
        var unit = new CountingCommunicationUnit();
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        var manager = CreateManager(factory, log);
        manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Signal,
                TimeSpan.FromMilliseconds(20)),
            _ => [unit]);

        await manager.StartAsync(CancellationToken.None);
        var client = factory.LastClient;
        await manager.StopAsync(CancellationToken.None);

        Assert.Equal(0, client.DisposeCount);

        await manager.DisposeAsync();
        await manager.DisposeAsync();

        Assert.Single(factory.CreatedClients);
        Assert.Same(client, factory.LastClient);
        Assert.Equal(1, client.DisposeCount);
    }

    [Fact]
    public async Task Stop_WhenOnePortDisconnectFails_StopsOtherPortAndPolling()
    {
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var signalPort = manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Signal,
                name: "SignalPort"),
            _ => []);
        var mesPort = manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Mes,
                name: "MesPort"),
            _ => []);

        await manager.StartAsync(CancellationToken.None);

        var signalClient = factory.CreatedClients[0];
        var mesClient = factory.CreatedClients[1];
        var signalDisconnectAttempt = 0;
        signalClient.DisconnectHandler = _ =>
        {
            if (Interlocked.Increment(
                    ref signalDisconnectAttempt) == 1)
            {
                return Task.FromException(
                    new InvalidOperationException(
                        "signal disconnect failed"));
            }

            return Task.CompletedTask;
        };

        var exception = await Assert.ThrowsAsync<AggregateException>(
            () => manager.StopAsync(CancellationToken.None));

        Assert.Contains(
            signalPort.Name,
            exception.ToString(),
            StringComparison.Ordinal);
        Assert.Equal(0, manager.ActivePollingTaskCount);
        Assert.True(signalClient.DisconnectCount >= 1);
        Assert.True(mesClient.DisconnectCount >= 1);

        await manager.DisposeAsync();

        Assert.Equal(1, signalClient.DisposeCount);
        Assert.Equal(1, mesClient.DisposeCount);
    }

    [Fact]
    public async Task Dispose_StopsCommunicationUnitsInRegistrationOrder()
    {
        var calls = new List<string>();
        var first = new RecordingCommunicationUnit("First", calls);
        var last = new RecordingCommunicationUnit("Last", calls);
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        var manager = CreateManager(factory, log);
        manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => [first, last]);

        await manager.DisposeAsync();

        Assert.Equal(
            ["stop:First", "stop:Last"],
            calls);
    }

    [Fact]
    public async Task Dispose_StopsUnitsBeforeDisconnectingAndDisposingClient()
    {
        var calls = new List<string>();
        var unit = new RecordingCommunicationUnit(
            "OrderedStop",
            calls);
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => [unit]);
        var client = factory.LastClient;
        client.DisconnectHandler = _ =>
        {
            calls.Add("disconnect");
            Assert.Equal(0, client.MessageSubscriberCount);
            return Task.CompletedTask;
        };
        client.DisposeHandler = () =>
        {
            calls.Add("dispose");
            return ValueTask.FromException(
                new InvalidOperationException(
                    "client dispose failed"));
        };

        var exception = await Assert.ThrowsAsync<AggregateException>(
            () => port.DisposeAsync().AsTask());

        Assert.Contains(
            "client dispose failed",
            exception.ToString(),
            StringComparison.Ordinal);
        Assert.Equal(
            [
                "stop:OrderedStop",
                "disconnect",
                "dispose"
            ],
            calls);
        Assert.Equal(0, client.MessageSubscriberCount);
        Assert.Equal(1, client.DisposeCount);

        await port.DisposeAsync();

        Assert.Equal(1, client.DisposeCount);
    }

    [Fact]
    public async Task Dispose_ContinuesOtherPortsWhenOnePortStopFails()
    {
        var calls = new List<string>();
        var failing = new FailingStopCommunicationUnit();
        var following = new RecordingCommunicationUnit("Following", calls);
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        var manager = CreateManager(factory, log);
        manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Signal,
                name: "SignalPort"),
            _ => [failing]);
        manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Mes,
                name: "MesPort"),
            _ => [following]);

        var exception = await Assert.ThrowsAsync<AggregateException>(
            () => manager.DisposeAsync().AsTask());

        Assert.Contains(
            "PLC 端口管理器释放未完成",
            exception.Message,
            StringComparison.Ordinal);
        Assert.Equal(["stop:Following"], calls);
        Assert.Equal(2, factory.CreatedClients.Count);
        Assert.All(
            factory.CreatedClients,
            client => Assert.Equal(1, client.DisposeCount));

        await manager.DisposeAsync();

        Assert.All(
            factory.CreatedClients,
            client => Assert.Equal(1, client.DisposeCount));
    }

    [Fact]
    public async Task ProcessCycle_SerializesExecuteAndQueuedWriteForSameUnit()
    {
        var unit = new ConcurrencyProbeCommunicationUnit("Serialized");
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => [unit]);

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        var processTask = port.ProcessCycleAsync(CancellationToken.None);
        await unit.WaitUntilExecuteEnteredAsync();

        port.QueueWrite(unit, "1", []);
        await Task.Delay(TimeSpan.FromMilliseconds(50));

        Assert.Equal(0, unit.WriteCount);
        Assert.Equal(1, unit.ActiveOperationCount);

        unit.ReleaseExecute();
        await processTask.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(
            ["execute", "write"],
            unit.Operations);
        Assert.Equal(1, unit.MaxConcurrentOperationCount);
    }

    [Fact]
    public async Task ProcessCycles_OnDifferentPorts_CanRunConcurrently()
    {
        var signalUnit = new ConcurrencyProbeCommunicationUnit("Signal");
        var mesUnit = new ConcurrencyProbeCommunicationUnit("Mes");
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var signalPort = manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Signal,
                name: "SignalPort"),
            _ => [signalUnit]);
        var mesPort = manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Mes,
                name: "MesPort"),
            _ => [mesUnit]);

        Assert.True(await signalPort.ConnectAsync(CancellationToken.None));
        Assert.True(await mesPort.ConnectAsync(CancellationToken.None));

        var signalCycle = signalPort.ProcessCycleAsync(
            CancellationToken.None);
        var mesCycle = mesPort.ProcessCycleAsync(CancellationToken.None);

        await Task.WhenAll(
                signalUnit.WaitUntilExecuteEnteredAsync(),
                mesUnit.WaitUntilExecuteEnteredAsync())
            .WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(1, signalUnit.ActiveOperationCount);
        Assert.Equal(1, mesUnit.ActiveOperationCount);

        signalUnit.ReleaseExecute();
        mesUnit.ReleaseExecute();
        await Task.WhenAll(signalCycle, mesCycle)
            .WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task ManagedPolling_ContinuesAfterCommunicationUnitException()
    {
        var secondExecution = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var throwingUnit = new ThrowOnceCommunicationUnit(
            secondExecution);
        var followingUnit = new CountingCommunicationUnit();
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Signal,
                TimeSpan.FromMilliseconds(20)),
            _ => [throwingUnit, followingUnit]);

        await manager.StartAsync(CancellationToken.None);

        await secondExecution.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await followingUnit.WaitForExecutionCountAsync(1);
        Assert.Contains(
            log.ErrorMessages,
            message => message.Contains(
                "轮询异常",
                StringComparison.Ordinal));

        await manager.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task
        ManagedPolling_WhenOnePortDisconnects_OtherPortContinues()
    {
        var signalUnit = new CountingCommunicationUnit();
        var mesUnit = new CountingCommunicationUnit();
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var signalPort = manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Signal,
                TimeSpan.FromMilliseconds(20),
                name: "SignalPort"),
            _ => [signalUnit]);
        var mesPort = manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Mes,
                TimeSpan.FromMilliseconds(20),
                name: "MesPort"),
            _ => [mesUnit]);

        await manager.StartAsync(CancellationToken.None);
        await Task.WhenAll(
                signalUnit.WaitForExecutionCountAsync(1),
                mesUnit.WaitForExecutionCountAsync(1))
            .WaitAsync(TimeSpan.FromSeconds(2));

        var signalClient = factory.CreatedClients[0];
        var mesClient = factory.CreatedClients[1];
        signalClient.ReconnectHandler = static _ =>
            Task.FromResult(false);
        signalClient.IsConnected = false;

        await WaitUntilAsync(
            () => signalPort.State
                == PlcConnectionState.Disconnected);
        var signalCountAfterDisconnect =
            signalUnit.ExecutionCount;
        var mesCountBefore =
            mesUnit.ExecutionCount;
        await mesUnit.WaitForExecutionCountAsync(
            mesCountBefore + 2);

        Assert.Equal(
            PlcConnectionState.Disconnected,
            signalPort.State);
        Assert.Equal(
            signalCountAfterDisconnect,
            signalUnit.ExecutionCount);
        Assert.Equal(
            PlcConnectionState.Connected,
            mesPort.State);
        Assert.Equal(0, mesClient.DisconnectCount);

        await manager.StopAsync(CancellationToken.None);

        Assert.Equal(0, manager.ActivePollingTaskCount);
    }

    [Fact]
    public async Task Start_CallerCancellationAfterSuccess_DoesNotStopPolling()
    {
        var unit = new GatedCommunicationUnit();
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Signal,
                TimeSpan.FromMilliseconds(20)),
            _ => [unit]);
        using var startupCancellation = new CancellationTokenSource();

        await manager.StartAsync(startupCancellation.Token);
        await unit.WaitUntilPausedAsync()
            .WaitAsync(TimeSpan.FromSeconds(2));
        startupCancellation.Cancel();
        startupCancellation.Dispose();
        unit.Release();

        await unit.WaitForExecutionCountAsync(2);
        Assert.Equal(
            PlcConnectionState.Connected,
            manager.GetPort("SignalPort").State);

        await manager.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Stop_WaitsForPollingAndAllowsAnotherStart()
    {
        var unit = new CountingCommunicationUnit();
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Mes,
                TimeSpan.FromMilliseconds(20)),
            _ => [unit]);

        await manager.StartAsync(CancellationToken.None);
        await unit.WaitForExecutionCountAsync(2);
        var client = factory.LastClient;
        Assert.Single(factory.CreatedClients);
        await manager.StopAsync(CancellationToken.None);

        var countAfterStop = unit.ExecutionCount;
        await Task.Delay(TimeSpan.FromMilliseconds(100));

        Assert.Equal(countAfterStop, unit.ExecutionCount);
        Assert.Equal(PlcConnectionState.Disconnected, port.State);
        Assert.Equal(0, client.DisposeCount);
        Assert.Single(factory.CreatedClients);

        await manager.StartAsync(CancellationToken.None);
        await unit.WaitForExecutionCountAsync(countAfterStop + 1);
        Assert.Same(client, factory.LastClient);
        Assert.Single(factory.CreatedClients);
        Assert.Equal(2, client.ConnectCount);
        await manager.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task
        Start_WhenPortConnectionFails_StartsPollingAndRecovers()
    {
        var unit = new CountingCommunicationUnit();
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        var reconnectAttempt = 0;
        factory.ClientFactory = () =>
        {
            var client = new FakePlcClient();
            client.ConnectHandler = _ =>
                Task.FromResult(false);
            client.ReconnectHandler = _ =>
            {
                if (Interlocked.Increment(
                        ref reconnectAttempt) < 2)
                {
                    return Task.FromResult(false);
                }

                client.IsConnected = true;
                return Task.FromResult(true);
            };
            return client;
        };

        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => [unit]);

        await manager.StartAsync(CancellationToken.None);

        Assert.Equal(1, manager.ActivePollingTaskCount);
        Assert.Single(factory.CreatedClients);
        var client = factory.CreatedClients[0];
        await unit.WaitForExecutionCountAsync(1);

        Assert.Equal(PlcConnectionState.Connected, port.State);
        Assert.Equal(1, client.ConnectCount);
        Assert.True(client.ReconnectCount >= 2);
        Assert.Equal(0, client.DisposeCount);

        await manager.StopAsync(CancellationToken.None);

        Assert.Equal(0, manager.ActivePollingTaskCount);
    }

    [Fact]
    public async Task Start_CancelledDuringConnection_CleansUpAndAllowsRetry()
    {
        var unit = new CountingCommunicationUnit();
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        var connectionEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var attempt = 0;
        factory.ClientFactory = () =>
        {
            var client = new FakePlcClient();
            client.ConnectHandler = async cancellationToken =>
            {
                if (Interlocked.Increment(ref attempt) == 1)
                {
                    connectionEntered.TrySetResult();
                    await Task.Delay(
                            Timeout.InfiniteTimeSpan,
                            cancellationToken)
                        .ConfigureAwait(false);
                }

                client.IsConnected = true;
                return true;
            };
            return client;
        };

        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            _ => [unit]);
        using var startupCancellation = new CancellationTokenSource();

        var startTask = manager.StartAsync(startupCancellation.Token);
        await connectionEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await startupCancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => startTask);

        Assert.Equal(PlcConnectionState.Disconnected, port.State);
        var client = factory.CreatedClients[0];
        Assert.Equal(0, client.DisposeCount);
        Assert.Equal(2, client.DisconnectCount);

        await manager.StartAsync(CancellationToken.None);

        Assert.Same(client, factory.LastClient);
        Assert.Single(factory.CreatedClients);
        Assert.Equal(PlcConnectionState.Connected, port.State);
        Assert.Equal(2, client.ConnectCount);

        await manager.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task
        Start_CancelledWithOnePendingConnection_CleansUpBothPorts()
    {
        var signalUnit = new CountingCommunicationUnit();
        var mesUnit = new CountingCommunicationUnit();
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        var mesConnectionEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var mesConnectAttempt = 0;
        factory.ClientFactoryByPortName = portName =>
        {
            var client = new FakePlcClient();
            if (!string.Equals(
                    portName,
                    "MesPort",
                    StringComparison.Ordinal))
            {
                return client;
            }

            client.ConnectHandler = async cancellationToken =>
            {
                if (Interlocked.Increment(
                        ref mesConnectAttempt) == 1)
                {
                    mesConnectionEntered.TrySetResult();
                    await Task.Delay(
                            Timeout.InfiniteTimeSpan,
                            cancellationToken)
                        .ConfigureAwait(false);
                }

                client.IsConnected = true;
                return true;
            };
            return client;
        };

        await using var manager = CreateManager(factory, log);
        var signalPort = manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Signal,
                name: "SignalPort"),
            _ => [signalUnit]);
        var mesPort = manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Mes,
                name: "MesPort"),
            _ => [mesUnit]);
        using var startupCancellation =
            new CancellationTokenSource();

        var startTask = manager.StartAsync(
            startupCancellation.Token);
        await mesConnectionEntered.Task
            .WaitAsync(TimeSpan.FromSeconds(2));
        await startupCancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => startTask);

        Assert.Equal(0, manager.ActivePollingTaskCount);
        Assert.Equal(
            PlcConnectionState.Disconnected,
            signalPort.State);
        Assert.Equal(
            PlcConnectionState.Disconnected,
            mesPort.State);
        Assert.Equal(2, factory.CreatedClients.Count);
        Assert.All(
            factory.CreatedClients,
            client => Assert.True(client.DisconnectCount >= 1));

        await manager.StartAsync(CancellationToken.None);
        await Task.WhenAll(
                signalUnit.WaitForExecutionCountAsync(1),
                mesUnit.WaitForExecutionCountAsync(1))
            .WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(2, manager.ActivePollingTaskCount);
        Assert.Equal(
            PlcConnectionState.Connected,
            signalPort.State);
        Assert.Equal(
            PlcConnectionState.Connected,
            mesPort.State);

        await manager.StopAsync(CancellationToken.None);

        Assert.Equal(0, manager.ActivePollingTaskCount);
    }

    private static PlcPortManager CreateManager(
        IPlcClientFactory factory,
        RecordingLogService log)
        => new(factory, log);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var timeoutAt = DateTimeOffset.UtcNow
            + TimeSpan.FromSeconds(2);
        while (!condition())
        {
            if (DateTimeOffset.UtcNow >= timeoutAt)
            {
                throw new TimeoutException(
                    "等待 PLC 端口状态变化超时。");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(10))
                .ConfigureAwait(false);
        }
    }

    private static PlcPortOptions CreateOptions(
        PlcPortKind portKind,
        TimeSpan? pollInterval = null,
        string name = "SignalPort")
        => new()
        {
            Name = name,
            Kind = portKind,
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
            PollInterval =
                pollInterval ?? PlcLegacyTiming.DefaultPollInterval
        };

    private sealed class ThrowOnceCommunicationUnit(
        TaskCompletionSource secondExecution) : ComUnit(
            "throwOnce",
            "ThrowOnce")
    {
        private int _executionCount;

		protected override ValueTask<bool> ExecuteCoreAsync(
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Interlocked.Increment(ref _executionCount);
            if (count == 1)
            {
                throw new InvalidOperationException("模拟通讯单元异常");
            }

            secondExecution.TrySetResult();
			return ValueTask.FromResult(true);
        }

		protected override ValueTask<bool> WriteCoreAsync(
            string result,
			string[]? data,
            CancellationToken cancellationToken)
			=> ValueTask.FromResult(true);
    }

    private sealed class FailingStopCommunicationUnit()
        : ComUnit("failingStop", "FailingStop")
    {
		protected override ValueTask<bool> ExecuteCoreAsync(
            CancellationToken cancellationToken)
			=> ValueTask.FromResult(true);

		protected override ValueTask<bool> WriteCoreAsync(
            string result,
			string[]? data,
            CancellationToken cancellationToken)
			=> ValueTask.FromResult(true);

        protected override ValueTask StopCoreAsync(
            CancellationToken cancellationToken)
            => ValueTask.FromException(
                new InvalidOperationException("模拟通讯单元停止异常"));
    }

    private sealed class CountingCommunicationUnit()
        : ComUnit("counting", "Following")
    {
        private int _executionCount;

        public int ExecutionCount => Volatile.Read(ref _executionCount);

        public async Task WaitForExecutionCountAsync(int expectedCount)
        {
            var timeoutAt = DateTimeOffset.UtcNow
                + TimeSpan.FromSeconds(2);

            while (ExecutionCount < expectedCount)
            {
                if (DateTimeOffset.UtcNow >= timeoutAt)
                {
                    throw new TimeoutException(
                        $"等待通讯单元执行次数达到 {expectedCount} 超时；"
                        + $"当前次数为 {ExecutionCount}。");
                }

                await Task.Delay(TimeSpan.FromMilliseconds(10))
                    .ConfigureAwait(false);
            }
        }

		protected override ValueTask<bool> ExecuteCoreAsync(
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _executionCount);
			return ValueTask.FromResult(true);
        }

		protected override ValueTask<bool> WriteCoreAsync(
            string result,
			string[]? data,
            CancellationToken cancellationToken)
			=> ValueTask.FromResult(true);
    }

    private sealed class GatedCommunicationUnit()
        : ComUnit("gated", "Gated")
    {
        private readonly TaskCompletionSource _paused =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _executionCount;

        public int ExecutionCount => Volatile.Read(ref _executionCount);

        public Task WaitUntilPausedAsync() => _paused.Task;

        public void Release() => _release.TrySetResult();

        public async Task WaitForExecutionCountAsync(int expectedCount)
        {
            var timeoutAt = DateTimeOffset.UtcNow
                + TimeSpan.FromSeconds(2);

            while (ExecutionCount < expectedCount)
            {
                if (DateTimeOffset.UtcNow >= timeoutAt)
                {
                    throw new TimeoutException(
                        $"等待通讯单元执行次数达到 {expectedCount} 超时；"
                        + $"当前次数为 {ExecutionCount}。");
                }

                await Task.Delay(TimeSpan.FromMilliseconds(10))
                    .ConfigureAwait(false);
            }
        }

		protected override async ValueTask<bool> ExecuteCoreAsync(
            CancellationToken cancellationToken)
        {
            var executionCount =
                Interlocked.Increment(ref _executionCount);

            if (executionCount == 1)
            {
                _paused.TrySetResult();
                await _release.Task.ConfigureAwait(false);
            }

			return true;
        }

		protected override ValueTask<bool> WriteCoreAsync(
            string result,
			string[]? data,
            CancellationToken cancellationToken)
			=> ValueTask.FromResult(true);
    }

    private sealed class ConcurrencyProbeCommunicationUnit
        : ComUnit
    {
        private readonly object _syncRoot = new();
        private readonly TaskCompletionSource _executeEntered =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _releaseExecute =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<string> _operations = [];

        private int _activeOperationCount;
        private int _maxConcurrentOperationCount;
        private int _writeCount;

        public ConcurrencyProbeCommunicationUnit(string name)
            : base($"concurrency.{name}", name)
        {
        }

        public int ActiveOperationCount =>
            Volatile.Read(ref _activeOperationCount);

        public int MaxConcurrentOperationCount =>
            Volatile.Read(ref _maxConcurrentOperationCount);

        public int WriteCount => Volatile.Read(ref _writeCount);

        public IReadOnlyList<string> Operations
        {
            get
            {
                lock (_syncRoot)
                {
                    return _operations.ToArray();
                }
            }
        }

        public Task WaitUntilExecuteEnteredAsync()
            => _executeEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        public void ReleaseExecute() => _releaseExecute.TrySetResult();

		protected override async ValueTask<bool> ExecuteCoreAsync(
            CancellationToken cancellationToken)
        {
            EnterOperation("execute");

            try
            {
                _executeEntered.TrySetResult();
                await _releaseExecute.Task
                    .WaitAsync(cancellationToken)
                    .ConfigureAwait(false);
            }
            finally
            {
                ExitOperation();
            }

			return true;
        }

		protected override ValueTask<bool> WriteCoreAsync(
            string result,
			string[]? data,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _writeCount);
            EnterOperation("write");

            try
            {
				return ValueTask.FromResult(true);
            }
            finally
            {
                ExitOperation();
            }
        }

        private void EnterOperation(string operation)
        {
            lock (_syncRoot)
            {
                _operations.Add(operation);
                _activeOperationCount++;
                _maxConcurrentOperationCount = Math.Max(
                    _maxConcurrentOperationCount,
                    _activeOperationCount);
            }
        }

        private void ExitOperation()
        {
            lock (_syncRoot)
            {
                _activeOperationCount--;
            }
        }
    }
}

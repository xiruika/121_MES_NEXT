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
            [unitA, unitB, unitC]);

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
            [first, disabled, last]);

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
    public async Task ProcessCycle_DisabledUnitStillProcessesQueuedWrite()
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
            [unit]);

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        port.QueueWrite(unit, "1", ["barcode"]);

        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Equal(
            ["write:Disabled:1"],
            calls);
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
            [throwingUnit, followingUnit]);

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
                [first, duplicate]));

        Assert.Contains("same", exception.Message, StringComparison.Ordinal);
        Assert.Empty(manager.GetStates());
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
            [first, last]);

        await manager.DisposeAsync();

        Assert.Equal(
            ["stop:First", "stop:Last"],
            calls);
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
            [failing]);
        manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Mes,
                name: "MesPort"),
            [following]);

        var exception = await Assert.ThrowsAsync<AggregateException>(
            () => manager.DisposeAsync().AsTask());

        Assert.Contains(
            "PLC 端口管理器释放未完成",
            exception.Message,
            StringComparison.Ordinal);
        Assert.Equal(["stop:Following"], calls);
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
            [unit]);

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
            [signalUnit]);
        var mesPort = manager.RegisterPort(
            CreateOptions(
                PlcPortKind.Mes,
                name: "MesPort"),
            [mesUnit]);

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
            [throwingUnit, followingUnit]);

        await manager.StartAsync(CancellationToken.None);

        await secondExecution.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(followingUnit.ExecutionCount >= 1);
        Assert.Contains(
            log.ErrorMessages,
            message => message.Contains(
                "轮询异常",
                StringComparison.Ordinal));

        await manager.StopAsync(CancellationToken.None);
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
            [unit]);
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
            [unit]);

        await manager.StartAsync(CancellationToken.None);
        await unit.WaitForExecutionCountAsync(2);
        await manager.StopAsync(CancellationToken.None);

        var countAfterStop = unit.ExecutionCount;
        await Task.Delay(TimeSpan.FromMilliseconds(100));

        Assert.Equal(countAfterStop, unit.ExecutionCount);
        Assert.Equal(PlcConnectionState.Disconnected, port.State);

        await manager.StartAsync(CancellationToken.None);
        await unit.WaitForExecutionCountAsync(countAfterStop + 1);
        await manager.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Start_WhenPortConnectionFails_CleansUpAndAllowsRetry()
    {
        var unit = new CountingCommunicationUnit();
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        var attempt = 0;
        factory.ClientFactory = () =>
        {
            var client = new FakePlcClient();
            if (Interlocked.Increment(ref attempt) == 1)
            {
                client.ConnectHandler = _ => Task.FromResult(false);
            }

            return client;
        };

        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            [unit]);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => manager.StartAsync(CancellationToken.None));

        Assert.Contains("连接失败", exception.Message, StringComparison.Ordinal);
        Assert.Equal(PlcConnectionState.Disconnected, port.State);
        Assert.Single(factory.CreatedClients);
        Assert.Equal(1, factory.CreatedClients[0].DisposeCount);

        await manager.StartAsync(CancellationToken.None);

        Assert.Equal(2, factory.CreatedClients.Count);
        Assert.Equal(PlcConnectionState.Connected, port.State);

        await manager.StopAsync(CancellationToken.None);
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
            if (Interlocked.Increment(ref attempt) == 1)
            {
                client.ConnectHandler = async cancellationToken =>
                {
                    connectionEntered.TrySetResult();
                    await Task.Delay(
                            Timeout.InfiniteTimeSpan,
                            cancellationToken)
                        .ConfigureAwait(false);
                    return true;
                };
            }

            return client;
        };

        await using var manager = CreateManager(factory, log);
        var port = manager.RegisterPort(
            CreateOptions(PlcPortKind.Signal),
            [unit]);
        using var startupCancellation = new CancellationTokenSource();

        var startTask = manager.StartAsync(startupCancellation.Token);
        await connectionEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await startupCancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => startTask);

        Assert.Equal(PlcConnectionState.Disconnected, port.State);
        Assert.Equal(1, factory.CreatedClients[0].DisposeCount);

        await manager.StartAsync(CancellationToken.None);

        Assert.Equal(2, factory.CreatedClients.Count);
        Assert.Equal(PlcConnectionState.Connected, port.State);

        await manager.StopAsync(CancellationToken.None);
    }

    private static PlcPortManager CreateManager(
        IPlcClientFactory factory,
        RecordingLogService log)
        => new(factory, log);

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

        protected override ValueTask ExecuteCoreAsync(
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Interlocked.Increment(ref _executionCount);
            if (count == 1)
            {
                throw new InvalidOperationException("模拟通讯单元异常");
            }

            secondExecution.TrySetResult();
            return ValueTask.CompletedTask;
        }

        protected override ValueTask WriteCoreAsync(
            string result,
            string[] data,
            CancellationToken cancellationToken)
            => ValueTask.CompletedTask;
    }

    private sealed class FailingStopCommunicationUnit()
        : ComUnit("failingStop", "FailingStop")
    {
        protected override ValueTask ExecuteCoreAsync(
            CancellationToken cancellationToken)
            => ValueTask.CompletedTask;

        protected override ValueTask WriteCoreAsync(
            string result,
            string[] data,
            CancellationToken cancellationToken)
            => ValueTask.CompletedTask;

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

        protected override ValueTask ExecuteCoreAsync(
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _executionCount);
            return ValueTask.CompletedTask;
        }

        protected override ValueTask WriteCoreAsync(
            string result,
            string[] data,
            CancellationToken cancellationToken)
            => ValueTask.CompletedTask;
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

        protected override async ValueTask ExecuteCoreAsync(
            CancellationToken cancellationToken)
        {
            var executionCount =
                Interlocked.Increment(ref _executionCount);

            if (executionCount == 1)
            {
                _paused.TrySetResult();
                await _release.Task.ConfigureAwait(false);
            }
        }

        protected override ValueTask WriteCoreAsync(
            string result,
            string[] data,
            CancellationToken cancellationToken)
            => ValueTask.CompletedTask;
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

        protected override async ValueTask ExecuteCoreAsync(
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
        }

        protected override ValueTask WriteCoreAsync(
            string result,
            string[] data,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _writeCount);
            EnterOperation("write");

            try
            {
                return ValueTask.CompletedTask;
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

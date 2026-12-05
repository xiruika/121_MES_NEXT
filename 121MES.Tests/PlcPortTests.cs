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

    private static PlcPortManager CreateManager(
        IPlcClientFactory factory,
        RecordingLogService log)
        => new(factory, log);

    private static PlcPortOptions CreateOptions(
        PlcPortKind portKind,
        TimeSpan? pollInterval = null)
        => new()
        {
            Name = "SignalPort",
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

    private sealed class CountingCommunicationUnit()
        : ComUnit("counting", "Following")
    {
        private int _executionCount;

        public int ExecutionCount => Volatile.Read(ref _executionCount);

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
}

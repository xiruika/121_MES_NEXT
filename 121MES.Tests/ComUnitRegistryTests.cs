using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ComUnitRegistryTests
{
    [Fact]
    public async Task Registry_UsesRegistrationOrderAndSkipsDisabledUnits()
    {
        var calls = new List<string>();
        var first = new MockComUnit(
            "first",
            "First",
            calls,
            [
                new ComUnitAddressConfiguration(
                    "trigger",
                    "D100",
                    ComUnitAddressAccess.ReadWrite)
            ]);
        var disabled = new MockComUnit(
            "disabled",
            "Disabled",
            calls,
            isEnabled: false);
        var last = new MockComUnit(
            "last",
            "Last",
            calls);
        await using var registry = new ComUnitRegistry();

        registry.RegisterRange([last, disabled, first]);

        Assert.Equal(
            ["last", "disabled", "first"],
            registry.GetExecutionOrder()
                .Select(registration => registration.Unit.Key));
        Assert.Equal(
            [0, 1, 2],
            registry.GetExecutionOrder()
                .Select(registration => registration.ExecutionIndex));
        Assert.Equal("D100", first.FindAddress("trigger")?.Address);

        await registry.ExecuteAsync(CancellationToken.None);

        Assert.Equal(["execute:Last", "execute:First"], calls);
        Assert.Equal(0, disabled.ExecutionCount);

        calls.Clear();
        disabled.IsEnabled = true;

        await registry.ExecuteAsync(CancellationToken.None);

        Assert.Equal(
            ["execute:Last", "execute:Disabled", "execute:First"],
            calls);
    }

    [Fact]
    public async Task FaultingUnit_IsRecordedAndDoesNotStopFollowingUnits()
    {
        var calls = new List<string>();
        var faulting = new MockComUnit(
            "faulting",
            "Faulting",
            calls,
            exception: new InvalidOperationException("模拟通讯异常"));
        var following = new MockComUnit(
            "following",
            "Following",
            calls);
        await using var registry = new ComUnitRegistry();
        registry.RegisterRange([faulting, following]);

        await registry.ExecuteAsync(CancellationToken.None);

        Assert.Equal(
            ComUnitRuntimeState.Faulted,
            faulting.State);
        Assert.Equal(
            ComUnitOperation.Execute,
            faulting.LastError?.Operation);
        Assert.Equal(
            "模拟通讯异常",
            faulting.LastError?.Exception.Message);
        Assert.Equal(
            ["execute:Faulting", "execute:Following"],
            calls);
    }

    [Fact]
    public async Task Unit_WriteUsesConfiguredResultsAndStopPreventsFurtherWork()
    {
        var calls = new List<string>();
        var unit = new MockComUnit("unit", "Unit", calls);
        await using var registry = new ComUnitRegistry();
        registry.Register(unit);

        await unit.WriteAsync("1", ["barcode"], CancellationToken.None);
        await registry.ExecuteAsync(CancellationToken.None);
        await registry.StopAsync(CancellationToken.None);
        await registry.ExecuteAsync(CancellationToken.None);

        Assert.Equal(
            [
                "write:Unit:1:barcode",
                "execute:Unit",
                "stop:Unit"
            ],
            calls);
        Assert.Equal(ComUnitRuntimeState.Stopped, unit.State);
        Assert.Equal(1, unit.ExecutionCount);
    }

    [Fact]
    public async Task Registry_RejectsDuplicateKeys()
    {
        var calls = new List<string>();
        var first = new MockComUnit("same", "First", calls);
        var duplicate = new MockComUnit("same", "Duplicate", calls);
        await using var registry = new ComUnitRegistry();
        registry.Register(first);

        var exception = Assert.Throws<ArgumentException>(
            () => registry.Register(duplicate));

        Assert.Contains("same", exception.Message, StringComparison.Ordinal);
        Assert.Single(registry.GetExecutionOrder());
    }

    private sealed class MockComUnit : ComUnit
    {
        private readonly List<string> _calls;
        private readonly Exception? _exception;
        private int _executionCount;

        public MockComUnit(
            string key,
            string name,
            List<string> calls,
            IReadOnlyList<ComUnitAddressConfiguration>? addresses = null,
            bool isEnabled = true,
            Exception? exception = null)
            : base(key, name, addresses, isEnabled)
        {
            _calls = calls;
            _exception = exception;
        }

        public int ExecutionCount => Volatile.Read(ref _executionCount);

        protected override ValueTask ExecuteCoreAsync(
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Interlocked.Increment(ref _executionCount);
            _calls.Add($"execute:{Name}");

            return _exception is null
                ? ValueTask.CompletedTask
                : ValueTask.FromException(_exception);
        }

        protected override ValueTask WriteCoreAsync(
            string result,
            string[] data,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _calls.Add($"write:{Name}:{result}:{string.Join(",", data)}");
            return ValueTask.CompletedTask;
        }

        protected override ValueTask StopCoreAsync(
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _calls.Add($"stop:{Name}");
            return ValueTask.CompletedTask;
        }
    }
}

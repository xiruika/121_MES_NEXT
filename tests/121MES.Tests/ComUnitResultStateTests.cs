using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ComUnitResultStateTests
{
    [Fact]
    public async Task Execute_True_MarksSuccessAndClearsError()
    {
        var unit = CreateUnit();
        unit.ExecuteHandler = _ => ValueTask.FromResult(true);

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(ComUnitRuntimeState.Idle, unit.State);
        Assert.Null(unit.LastError);
    }

    [Fact]
    public async Task Execute_False_MarksFailedWithOperationDetails()
    {
        var unit = CreateUnit();
        unit.ExecuteHandler = _ => ValueTask.FromResult(false);
        var before = DateTimeOffset.UtcNow;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));

        var after = DateTimeOffset.UtcNow;
        var error = Assert.IsType<ComUnitError>(unit.LastError);
        Assert.Equal(ComUnitRuntimeState.Faulted, unit.State);
        Assert.Equal(unit.Key, error.UnitKey);
        Assert.Equal(ComUnitOperation.Execute, error.Operation);
        Assert.InRange(error.OccurredAt, before, after);
        Assert.Contains(
            $"'{unit.Key}'",
            error.Exception.Message,
            StringComparison.Ordinal);
        Assert.Contains(
            nameof(ComUnitOperation.Execute),
            error.Exception.Message,
            StringComparison.Ordinal);
        Assert.Contains(
            "false",
            error.Exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Write_True_MarksSuccessAndClearsError()
    {
        var unit = CreateUnit();
        unit.WriteHandler = (_, _, _) => ValueTask.FromResult(true);

        Assert.True(
            await unit.WriteAsync(
                "1",
                [],
                CancellationToken.None));
        Assert.Equal(ComUnitRuntimeState.Idle, unit.State);
        Assert.Null(unit.LastError);
    }

    [Fact]
    public async Task Write_False_MarksFailedWithOperationDetails()
    {
        var unit = CreateUnit();
        unit.WriteHandler = (_, _, _) => ValueTask.FromResult(false);

        Assert.False(
            await unit.WriteAsync(
                "1",
                [],
                CancellationToken.None));

        var error = Assert.IsType<ComUnitError>(unit.LastError);
        Assert.Equal(ComUnitRuntimeState.Faulted, unit.State);
        Assert.Equal(unit.Key, error.UnitKey);
        Assert.Equal(ComUnitOperation.Write, error.Operation);
        Assert.Contains(
            nameof(ComUnitOperation.Write),
            error.Exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Execute_Exception_MarksFaulted()
    {
        var unit = CreateUnit();
        var expected = new InvalidOperationException("execute failed");
        unit.ExecuteHandler = _ =>
            ValueTask.FromException<bool>(expected);

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(
            () => unit.ExecuteAsync(CancellationToken.None).AsTask());

        Assert.Same(expected, actual);
        Assert.Equal(ComUnitRuntimeState.Faulted, unit.State);
        Assert.Equal(ComUnitOperation.Execute, unit.LastError?.Operation);
        Assert.Same(expected, unit.LastError?.Exception);
    }

    [Fact]
    public async Task Write_Exception_MarksFaulted()
    {
        var unit = CreateUnit();
        var expected = new InvalidOperationException("write failed");
        unit.WriteHandler = (_, _, _) =>
            ValueTask.FromException<bool>(expected);

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(
            () => unit.WriteAsync(
                    "1",
                    [],
                    CancellationToken.None)
                .AsTask());

        Assert.Same(expected, actual);
        Assert.Equal(ComUnitRuntimeState.Faulted, unit.State);
        Assert.Equal(ComUnitOperation.Write, unit.LastError?.Operation);
        Assert.Same(expected, unit.LastError?.Exception);
    }

    [Fact]
    public async Task Execute_Cancellation_ReturnsToIdleWithoutError()
    {
        var unit = CreateUnit();
        var entered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        unit.ExecuteHandler = async cancellationToken =>
        {
            entered.TrySetResult();
            await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    cancellationToken)
                .ConfigureAwait(false);
            return true;
        };
        using var cancellation = new CancellationTokenSource();

        var operation = unit.ExecuteAsync(cancellation.Token).AsTask();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => operation);
        Assert.Equal(ComUnitRuntimeState.Idle, unit.State);
        Assert.Null(unit.LastError);
    }

    [Fact]
    public async Task DisabledUnit_ReturnsFalseWithoutRunningOrFaulting()
    {
        var unit = CreateUnit();
        unit.IsEnabled = false;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.False(
            await unit.WriteAsync(
                "1",
                [],
                CancellationToken.None));

        Assert.Equal(0, unit.ExecuteCallCount);
        Assert.Equal(0, unit.WriteCallCount);
        Assert.Equal(ComUnitRuntimeState.Idle, unit.State);
        Assert.Null(unit.LastError);
    }

    [Fact]
    public async Task StoppedUnit_ReturnsFalseWithoutRunningOrFaulting()
    {
        var unit = CreateUnit();
        await unit.StopAsync(CancellationToken.None);

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.False(
            await unit.WriteAsync(
                "1",
                [],
                CancellationToken.None));

        Assert.Equal(0, unit.ExecuteCallCount);
        Assert.Equal(0, unit.WriteCallCount);
        Assert.Equal(ComUnitRuntimeState.Stopped, unit.State);
        Assert.Null(unit.LastError);
    }

    [Fact]
    public async Task ContinuousFailureThenSuccess_ClearsPreviousError()
    {
        var unit = CreateUnit();
        var results = new Queue<bool>([false, true]);
        unit.ExecuteHandler = _ =>
            ValueTask.FromResult(results.Dequeue());

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(ComUnitRuntimeState.Faulted, unit.State);
        Assert.NotNull(unit.LastError);

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(ComUnitRuntimeState.Idle, unit.State);
        Assert.Null(unit.LastError);
    }

    [Fact]
    public async Task CancellationAfterFailure_PreservesLastError()
    {
        var unit = CreateUnit();
        unit.ExecuteHandler = _ => ValueTask.FromResult(false);
        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        var previousError = Assert.IsType<ComUnitError>(unit.LastError);
        var entered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        unit.ExecuteHandler = async cancellationToken =>
        {
            entered.TrySetResult();
            await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    cancellationToken)
                .ConfigureAwait(false);
            return true;
        };
        using var cancellation = new CancellationTokenSource();

        var operation = unit.ExecuteAsync(cancellation.Token).AsTask();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => operation);

        Assert.Equal(ComUnitRuntimeState.Idle, unit.State);
        Assert.Same(previousError, unit.LastError);
    }

    private static StubComUnit CreateUnit()
        => new("result.test", "结果状态测试");

    private sealed class StubComUnit(
        string key,
        string name) : ComUnit(key, name)
    {
        private int _executeCallCount;
        private int _writeCallCount;

        public Func<CancellationToken, ValueTask<bool>>
            ExecuteHandler { get; set; } =
                static _ => ValueTask.FromResult(true);

        public Func<string, string[]?, CancellationToken, ValueTask<bool>>
            WriteHandler { get; set; } =
                static (_, _, _) => ValueTask.FromResult(true);

        public int ExecuteCallCount =>
            Volatile.Read(ref _executeCallCount);

        public int WriteCallCount =>
            Volatile.Read(ref _writeCallCount);

        protected override ValueTask<bool> ExecuteCoreAsync(
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _executeCallCount);
            return ExecuteHandler(cancellationToken);
        }

        protected override ValueTask<bool> WriteCoreAsync(
            string result,
            string[]? data,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _writeCallCount);
            return WriteHandler(
                result,
                data,
                cancellationToken);
        }
    }
}

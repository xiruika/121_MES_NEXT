using Mes121.Contracts;

namespace Mes121.TestPlugins;

/// <summary>
/// 提供不声明界面的纯后台测试插件。
/// </summary>
public sealed class HeadlessTestPlugin : IPlugin
{
    private readonly object _syncRoot = new();
    private TaskCompletionSource? _backgroundStopSignal;
    private int _startCount;
    private int _stopCount;
    private int _workerRunning;

    /// <inheritdoc />
    public string Id => "test.headless";

    /// <inheritdoc />
    public string Name => "纯后台测试插件";

    /// <inheritdoc />
    public bool AutoStart => false;

    public int StartCount => Volatile.Read(ref _startCount);

    public int StopCount => Volatile.Read(ref _stopCount);

    public bool WorkerRunning => Volatile.Read(ref _workerRunning) == 1;

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_syncRoot)
        {
            if (_backgroundStopSignal is not null)
            {
                return Task.CompletedTask;
            }

            Interlocked.Increment(ref _startCount);
            _backgroundStopSignal = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref _workerRunning, 1);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync()
    {
        Interlocked.Increment(ref _stopCount);

        Task backgroundTask;
        lock (_syncRoot)
        {
            if (_backgroundStopSignal is null)
            {
                return;
            }

            backgroundTask = _backgroundStopSignal.Task;
            _backgroundStopSignal.TrySetResult();
            _backgroundStopSignal = null;
            Volatile.Write(ref _workerRunning, 0);
        }

        await backgroundTask.ConfigureAwait(false);
    }
}

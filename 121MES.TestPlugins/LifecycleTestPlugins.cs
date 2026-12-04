using System.Windows;
using System.Windows.Controls;
using Mes121.Contracts;

namespace Mes121.TestPlugins;

/// <summary>
/// 提供可观察启动、停止和后台任务状态的测试插件基础类。
/// </summary>
public abstract class TestPluginBase : IPlugin
{
    private readonly object _syncRoot = new();

    private CancellationTokenSource? _workerCancellation;
    private Task? _workerTask;
    private int _startCount;
    private int _stopCount;
    private int _workerRunning;

    public abstract string Id { get; }

    public abstract string Name { get; }

    public int StartCount => Volatile.Read(ref _startCount);

    public int StopCount => Volatile.Read(ref _stopCount);

    public bool WorkerRunning => Volatile.Read(ref _workerRunning) == 1;

    protected virtual TimeSpan StartDelay => TimeSpan.Zero;

    protected virtual TimeSpan StopDelay => TimeSpan.Zero;

    public virtual FrameworkElement CreateView()
    {
        return new Border
        {
            Child = new TextBlock
            {
                Text = Name
            }
        };
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _startCount);

        if (StartDelay > TimeSpan.Zero)
        {
            await Task.Delay(StartDelay, cancellationToken).ConfigureAwait(false);
        }

        await StartCoreAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task StopAsync()
    {
        Interlocked.Increment(ref _stopCount);

        if (StopDelay > TimeSpan.Zero)
        {
            await Task.Delay(StopDelay).ConfigureAwait(false);
        }

        await StopCoreAsync().ConfigureAwait(false);
    }

    protected virtual Task StartCoreAsync(CancellationToken cancellationToken)
    {
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        lock (_syncRoot)
        {
            Volatile.Write(ref _workerRunning, 1);
            _workerCancellation = cancellation;
            _workerTask = RunWorkerAsync(cancellation.Token);
        }

        return Task.CompletedTask;
    }

    protected virtual async Task StopCoreAsync()
    {
        CancellationTokenSource? cancellation;
        Task? workerTask;

        lock (_syncRoot)
        {
            cancellation = _workerCancellation;
            workerTask = _workerTask;
            _workerCancellation = null;
            _workerTask = null;
        }

        if (cancellation is null || workerTask is null)
        {
            return;
        }

        cancellation.Cancel();

        try
        {
            await workerTask.ConfigureAwait(false);
        }
        finally
        {
            cancellation.Dispose();
        }
    }

    private async Task RunWorkerAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            Volatile.Write(ref _workerRunning, 0);
        }
    }
}

/// <summary>正常运行插件 A。</summary>
public sealed class RunningPluginA : TestPluginBase
{
    public override string Id => "test.running-a";

    public override string Name => "测试插件 A";
}

/// <summary>正常运行插件 B。</summary>
public sealed class RunningPluginB : TestPluginBase
{
    public override string Id => "test.running-b";

    public override string Name => "测试插件 B";
}

/// <summary>用于观察启动中和停止中状态的慢插件。</summary>
public sealed class SlowPlugin : TestPluginBase
{
    public override string Id => "test.slow";

    public override string Name => "慢速测试插件";

    protected override TimeSpan StartDelay => TimeSpan.FromMilliseconds(200);

    protected override TimeSpan StopDelay => TimeSpan.FromMilliseconds(200);
}

/// <summary>启动时抛出异常的插件。</summary>
public sealed class StartFailurePlugin : TestPluginBase
{
    public override string Id => "test.start-failure";

    public override string Name => "启动失败测试插件";

    protected override Task StartCoreAsync(CancellationToken cancellationToken)
    {
        throw new InvalidOperationException("测试启动失败。");
    }
}

/// <summary>停止时抛出异常且不保留后台任务的插件。</summary>
public sealed class StopFailurePlugin : TestPluginBase
{
    public override string Id => "test.stop-failure";

    public override string Name => "停止失败测试插件";

    protected override Task StartCoreAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    protected override Task StopCoreAsync()
    {
        throw new InvalidOperationException("测试停止失败。");
    }
}

/// <summary>用于验证重复 Id 被跳过的测试插件。</summary>
public sealed class DuplicatePluginA : TestPluginBase
{
    public override string Id => "test.duplicate";

    public override string Name => "重复测试插件 A";
}

/// <summary>用于验证重复 Id 被跳过的测试插件。</summary>
public sealed class DuplicatePluginB : TestPluginBase
{
    public override string Id => "test.duplicate";

    public override string Name => "重复测试插件 B";
}

/// <summary>用于验证无界面提示的测试插件。</summary>
public sealed class NoViewPlugin : TestPluginBase
{
    public override string Id => "test.no-view";

    public override string Name => "无界面测试插件";

    public override FrameworkElement CreateView()
    {
        return null!;
    }
}

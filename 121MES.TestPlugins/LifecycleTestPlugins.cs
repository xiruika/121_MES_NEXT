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
    private CancellationToken _runToken;
    private int _startCount;
    private int _stopCount;
    private int _runGeneration;
    private int _workerRunning;

    public abstract string Id { get; }

    public abstract string Name { get; }

    public virtual bool AutoStart => false;

    public int StartCount => Volatile.Read(ref _startCount);

    public int StopCount => Volatile.Read(ref _stopCount);

    public bool WorkerRunning => Volatile.Read(ref _workerRunning) == 1;

    public CancellationToken RunToken
    {
        get
        {
            lock (_syncRoot)
            {
                return _runToken;
            }
        }
    }

    public int RunGeneration
    {
        get
        {
            lock (_syncRoot)
            {
                return _runGeneration;
            }
        }
    }

    public bool WorkerTaskCompleted
    {
        get
        {
            lock (_syncRoot)
            {
                return _workerTask?.IsCompleted ?? true;
            }
        }
    }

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
            _runToken = cancellation.Token;
            _runGeneration++;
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

    public override bool AutoStart => true;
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

    public override bool AutoStart => true;

    protected override Task StartCoreAsync(CancellationToken cancellationToken)
    {
        throw new InvalidOperationException("测试启动失败。");
    }
}

/// <summary>首次停止时抛出异常，用于验证停止失败后的资源保留和重试。</summary>
public sealed class StopFailurePlugin : TestPluginBase
{
    private int _stopAttemptCount;

    public override string Id => "test.stop-failure";

    public override string Name => "停止失败测试插件";

    public int StopAttemptCount => Volatile.Read(ref _stopAttemptCount);

    protected override async Task StopCoreAsync()
    {
        if (Interlocked.Increment(ref _stopAttemptCount) == 1)
        {
            throw new InvalidOperationException("测试停止失败。");
        }

        await base.StopCoreAsync().ConfigureAwait(false);
    }
}

/// <summary>启动过程保持挂起，用于验证启动操作取消后的清理。</summary>
public sealed class StartupCancellationPlugin : IPlugin
{
    private readonly object _syncRoot = new();
    private readonly TaskCompletionSource _startEntered =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private CancellationToken _runToken;
    private int _stopCount;
    private int _workerRunning;

    public string Id => "test.startup-cancellation";

    public string Name => "启动取消测试插件";

    public bool AutoStart => false;

    public Task StartEntered => _startEntered.Task;

    public int StopCount => Volatile.Read(ref _stopCount);

    public bool WorkerRunning => Volatile.Read(ref _workerRunning) == 1;

    public CancellationToken RunToken
    {
        get
        {
            lock (_syncRoot)
            {
                return _runToken;
            }
        }
    }

    public FrameworkElement CreateView()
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
        lock (_syncRoot)
        {
            _runToken = cancellationToken;
        }

        Volatile.Write(ref _workerRunning, 1);
        _startEntered.TrySetResult();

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

    public Task StopAsync()
    {
        Interlocked.Increment(ref _stopCount);
        return Task.CompletedTask;
    }
}

/// <summary>启动后后台任务失败，并在停止时向管理器报告异常的插件。</summary>
public sealed class BackgroundFailurePlugin : IPlugin
{
    private Task _backgroundTask = Task.CompletedTask;

    public string Id => "test.background-failure";

    public string Name => "后台任务失败测试插件";

    public bool AutoStart => false;

    public FrameworkElement CreateView()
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
        cancellationToken.ThrowIfCancellationRequested();

        _backgroundTask = Task.Run(
            async () =>
            {
                await Task.Yield();
                throw new InvalidOperationException("测试后台任务异常。");
            });

        // 模拟插件启动后后台任务已异常；插件在停止时把异常返回给管理器。
        try
        {
            await _backgroundTask.ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
        }
    }

    public async Task StopAsync()
    {
        await _backgroundTask.ConfigureAwait(false);
    }
}

/// <summary>用于验证启动失败插件之后的自动启动仍会继续。</summary>
public sealed class AutoStartRecoveryPlugin : TestPluginBase
{
    public override string Id => "test.z.auto-start-recovery";

    public override string Name => "自动启动恢复测试插件";

    public override bool AutoStart => true;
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

/// <summary>
/// 启动过程中先创建后台任务、随后同步抛出异常的插件，
/// 用于验证启动失败后宿主会取消运行令牌并清理已创建的资源。
/// </summary>
public sealed class LateStartFailurePlugin : IPlugin
{
    private readonly object _syncRoot = new();

    private CancellationTokenSource? _workerCancellation;
    private Task? _workerTask;
    private int _startCount;
    private int _stopCount;
    private int _workerRunning;

    public string Id => "test.late-start-failure";

    public string Name => "启动后期失败测试插件";

    public bool AutoStart => false;

    public int StartCount => Volatile.Read(ref _startCount);

    public int StopCount => Volatile.Read(ref _stopCount);

    public bool WorkerRunning => Volatile.Read(ref _workerRunning) == 1;

    public FrameworkElement CreateView()
    {
        return new Border
        {
            Child = new TextBlock
            {
                Text = Name
            }
        };
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _startCount);

        var linkedCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        lock (_syncRoot)
        {
            _workerCancellation = linkedCancellation;
            _workerTask = RunWorkerAsync(linkedCancellation.Token);
            Volatile.Write(ref _workerRunning, 1);
        }

        throw new InvalidOperationException("测试启动后期失败。");
    }

    public async Task StopAsync()
    {
        Interlocked.Increment(ref _stopCount);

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

/// <summary>
/// 初始化阶段抛出异常的插件，用于验证加载异常隔离，
/// 即单个插件初始化失败不影响同一入口中的其他插件。
/// </summary>
public sealed class InitializationFailurePlugin : TestPluginBase, IPlugin
{
    public override string Id => "test.initialization-failure";

    public override string Name => "初始化失败测试插件";

    /// <inheritdoc />
    public void Initialize(IPluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        throw new InvalidOperationException("测试初始化失败。");
    }
}

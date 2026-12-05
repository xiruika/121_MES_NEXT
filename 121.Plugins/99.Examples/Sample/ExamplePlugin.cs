using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Mes121.Contracts;
using Mes121.SamplePlugin.ViewModels;
using Mes121.SamplePlugin.Views;

namespace Mes121.SamplePlugin;

/// <summary>
/// 示例插件共用实现，集中处理 ViewModel、View 和后台任务生命周期。
/// </summary>
public abstract class SamplePluginBase : IPlugin
{
    private static readonly TimeSpan StatusUpdateInterval = TimeSpan.FromSeconds(1);

    private readonly object _stateSyncRoot = new();
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);

    private IPluginContext? _pluginContext;
    private SamplePluginViewModel? _viewModel;
    private SamplePluginView? _view;
    private CancellationTokenSource? _workerCancellation;
    private Task? _workerTask;
    private bool _hasStopped;

    /// <inheritdoc />
    public abstract string Id { get; }

    /// <inheritdoc />
    public abstract string Name { get; }

    /// <inheritdoc />
    public virtual bool AutoStart => false;

    /// <summary>
    /// 当前插件界面的说明文字。
    /// </summary>
    protected abstract string Description { get; }

    /// <inheritdoc />
    public void Initialize(IPluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        lock (_stateSyncRoot)
        {
            _pluginContext = context;
        }
    }

    /// <inheritdoc />
    public FrameworkElement CreateView()
    {
        lock (_stateSyncRoot)
        {
            if (_view is null)
            {
                _view = new SamplePluginView();
                _viewModel ??= CreateViewModel(_view.Dispatcher);
                _view.DataContext = _viewModel;

                if (_hasStopped)
                {
                    _viewModel.MarkStopped();
                }
                else if (_workerTask is { IsCompleted: false })
                {
                    _viewModel.MarkRunning();
                }
            }

            return _view;
        }
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            lock (_stateSyncRoot)
            {
                if (_workerTask is { IsCompleted: false })
                {
                    return;
                }

                if (_workerTask is { IsCompleted: true })
                {
                    _workerCancellation?.Dispose();
                    _workerCancellation = null;
                    _workerTask = null;
                }

                _workerCancellation =
                    CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                _workerTask = RunBackgroundTaskAsync(_workerCancellation.Token);
                _hasStopped = false;
                _viewModel?.MarkRunning();
            }

            _pluginContext?.LogInfo($"{Name} 已启动后台任务。");
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <inheritdoc />
    public async Task StopAsync()
    {
        await _lifecycleGate.WaitAsync().ConfigureAwait(false);

        try
        {
            Task? workerTask;
            CancellationTokenSource? workerCancellation;
            SamplePluginViewModel? viewModel;

            lock (_stateSyncRoot)
            {
                workerTask = _workerTask;
                workerCancellation = _workerCancellation;
                viewModel = _viewModel;
                _hasStopped = true;
            }

            if (workerTask is null || workerCancellation is null)
            {
                viewModel?.MarkStopped();
                return;
            }

            viewModel?.MarkStopped();
            workerCancellation.Cancel();

            try
            {
                await workerTask.ConfigureAwait(false);
            }
            finally
            {
                lock (_stateSyncRoot)
                {
                    if (ReferenceEquals(_workerTask, workerTask))
                    {
                        _workerTask = null;
                    }

                    if (ReferenceEquals(_workerCancellation, workerCancellation))
                    {
                        _workerCancellation = null;
                    }
                }

                workerCancellation.Dispose();
            }

            _pluginContext?.LogInfo($"{Name} 后台任务已停止。");
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private SamplePluginViewModel CreateViewModel(Dispatcher dispatcher)
    {
        return new SamplePluginViewModel(
            Name,
            Description,
            dispatcher);
    }

    private async Task RunBackgroundTaskAsync(CancellationToken cancellationToken)
    {
        var elapsed = Stopwatch.StartNew();

        try
        {
            while (true)
            {
                await Task.Delay(StatusUpdateInterval, cancellationToken)
                    .ConfigureAwait(false);

                cancellationToken.ThrowIfCancellationRequested();
                var viewModel = Volatile.Read(ref _viewModel);
                viewModel?.UpdateRuntime(elapsed.Elapsed);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }
}

/// <summary>
/// 提供一个用于验证插件加载、MVVM 绑定和生命周期的最小示例插件。
/// </summary>
public sealed class ExamplePlugin : SamplePluginBase
{
    /// <inheritdoc />
    public override string Id => "sample.plugin";

    /// <inheritdoc />
    public override string Name => "示例插件";

    /// <inheritdoc />
    public override bool AutoStart => true;

    /// <inheritdoc />
    protected override string Description =>
        "这是第一个示例插件，界面通过 ViewModel 数据绑定显示。";
}

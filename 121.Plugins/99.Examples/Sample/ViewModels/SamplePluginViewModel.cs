using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Mes121.SamplePlugin.ViewModels;

/// <summary>
/// 示例插件界面状态和用户操作。
/// </summary>
public sealed partial class SamplePluginViewModel : ObservableObject
{
    private readonly Dispatcher _dispatcher;
    private int _isRunning;
    private long _stateVersion;

    /// <summary>
    /// 创建示例插件 ViewModel。
    /// </summary>
    /// <param name="title">界面标题。</param>
    /// <param name="description">界面说明。</param>
    /// <param name="dispatcher">界面所属的 WPF Dispatcher。</param>
    public SamplePluginViewModel(
        string title,
        string description,
        Dispatcher dispatcher)
    {
        Title = title;
        Description = description;
        _dispatcher = dispatcher
            ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    /// <summary>
    /// 界面标题。
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// 界面说明。
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// 当前示例状态。
    /// </summary>
    [ObservableProperty]
    private string _status = "插件已加载，等待启动。";

    /// <summary>
    /// 用户操作后的界面反馈。
    /// </summary>
    [ObservableProperty]
    private string _feedback = "点击按钮可验证命令和 MVVM 数据绑定。";

    /// <summary>
    /// 执行示例操作。
    /// </summary>
    [RelayCommand]
    private void PerformSampleAction()
    {
        Feedback = $"{Title}的按钮已通过 RelayCommand 调用 ViewModel。";
    }

    /// <summary>
    /// 更新后台任务运行状态。
    /// </summary>
    public void MarkRunning()
    {
        var stateVersion = Interlocked.Increment(ref _stateVersion);
        Interlocked.Exchange(ref _isRunning, 1);
        QueueStatusUpdate(
            "后台任务正在运行。",
            stateVersion,
            requireRunningState: true);
    }

    /// <summary>
    /// 更新后台任务运行时长。
    /// </summary>
    /// <param name="elapsed">已运行时长。</param>
    public void UpdateRuntime(TimeSpan elapsed)
    {
        if (Volatile.Read(ref _isRunning) == 0)
        {
            return;
        }

        QueueStatusUpdate(
            $"后台任务正在运行，已运行 {elapsed.TotalSeconds:F0} 秒。",
            Volatile.Read(ref _stateVersion),
            requireRunningState: true);
    }

    /// <summary>
    /// 更新为已停止状态。
    /// </summary>
    public void MarkStopped()
    {
        var stateVersion = Interlocked.Increment(ref _stateVersion);
        Interlocked.Exchange(ref _isRunning, 0);
        QueueStatusUpdate(
            "插件已停止。",
            stateVersion,
            requireRunningState: false);
    }

    private void QueueStatusUpdate(
        string status,
        long stateVersion,
        bool requireRunningState)
    {
        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
        {
            return;
        }

        if (_dispatcher.CheckAccess())
        {
            ApplyStatus(status, stateVersion, requireRunningState);
            return;
        }

        try
        {
            _dispatcher.BeginInvoke(
                DispatcherPriority.DataBind,
                new Action(
                    () => ApplyStatus(
                        status,
                        stateVersion,
                        requireRunningState)));
        }
        catch (InvalidOperationException)
        {
            // 应用正在关闭时 Dispatcher 可能拒绝新的回调。
        }
    }

    private void ApplyStatus(
        string status,
        long stateVersion,
        bool requireRunningState)
    {
        if (stateVersion != Volatile.Read(ref _stateVersion))
        {
            return;
        }

        if (requireRunningState
            && Volatile.Read(ref _isRunning) == 0)
        {
            return;
        }

        Status = status;
    }
}

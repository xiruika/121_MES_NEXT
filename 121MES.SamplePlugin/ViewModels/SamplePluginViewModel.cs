using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Mes121.SamplePlugin.ViewModels;

/// <summary>
/// 示例插件界面状态和用户操作。
/// </summary>
public sealed partial class SamplePluginViewModel : ObservableObject
{
    /// <summary>
    /// 创建示例插件 ViewModel。
    /// </summary>
    /// <param name="title">界面标题。</param>
    /// <param name="description">界面说明。</param>
    public SamplePluginViewModel(string title, string description)
    {
        Title = title;
        Description = description;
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
        Status = "后台任务正在运行。";
    }

    /// <summary>
    /// 更新后台任务运行时长。
    /// </summary>
    /// <param name="elapsed">已运行时长。</param>
    public void UpdateRuntime(TimeSpan elapsed)
    {
        Status = $"后台任务正在运行，已运行 {elapsed.TotalSeconds:F0} 秒。";
    }

    /// <summary>
    /// 更新为已停止状态。
    /// </summary>
    public void MarkStopped()
    {
        Status = "插件已停止。";
    }
}

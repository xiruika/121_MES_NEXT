using CommunityToolkit.Mvvm.ComponentModel;
using Mes121.App.Services;
using Mes121.Contracts;

namespace Mes121.App.ViewModels;

/// <summary>
/// 表示左侧插件菜单中的一个插件及其实时运行状态。
/// </summary>
internal sealed partial class PluginMenuItemViewModel : ObservableObject, IDisposable
{
    private readonly IPluginService _pluginService;
    private int _isDisposed;

    /// <summary>
    /// 创建插件菜单项并读取初始状态。
    /// </summary>
    /// <param name="pluginService">提供插件当前状态和错误。</param>
    /// <param name="plugin">菜单项对应的插件。</param>
    public PluginMenuItemViewModel(IPluginService pluginService, IPlugin plugin)
    {
        _pluginService = pluginService
            ?? throw new ArgumentNullException(nameof(pluginService));
        Plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));

        RefreshStatus();
    }

    /// <summary>获取菜单项对应的插件实例。</summary>
    public IPlugin Plugin { get; }

    /// <summary>获取插件唯一 Id。</summary>
    public string Id => Plugin.Id;

    /// <summary>获取插件菜单名称。</summary>
    public string Name => Plugin.Name;

    /// <summary>获取插件当前状态；插件不在活动注册表中时为 null。</summary>
    [ObservableProperty]
    private PluginStatus? _status;

    /// <summary>获取适合菜单显示的状态文本。</summary>
    public string StatusText => Status switch
    {
        PluginStatus.Loaded => "已加载",
        PluginStatus.Starting => "启动中",
        PluginStatus.Running => "运行中",
        PluginStatus.Stopping => "停止中",
        PluginStatus.Stopped => "已停止",
        PluginStatus.Faulted => "故障",
        _ => "未注册"
    };

    /// <summary>获取插件最近一次失败信息。</summary>
    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>获取适合界面单行显示的错误摘要。</summary>
    public string? ErrorMessageSummary => string.IsNullOrWhiteSpace(ErrorMessage)
        ? null
        : ErrorMessage
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();

    partial void OnStatusChanged(PluginStatus? value)
    {
        OnPropertyChanged(nameof(StatusText));
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(ErrorMessageSummary));
    }

    /// <summary>
    /// 从插件管理器读取当前状态。调用方应在 UI 线程执行此方法。
    /// </summary>
    public void RefreshStatus()
    {
        if (Volatile.Read(ref _isDisposed) != 0)
        {
            return;
        }

        ApplyStatus(
            _pluginService.GetPluginStatus(Id),
            _pluginService.GetPluginError(Id));
    }

    /// <summary>
    /// 阻止仍在 UI 队列中的旧状态更新写入已释放的菜单项。
    /// </summary>
    internal void ApplyStatus(PluginStatus? status, string? errorMessage)
    {
        if (Volatile.Read(ref _isDisposed) != 0)
        {
            return;
        }

        Status = status;
        ErrorMessage = errorMessage;
    }

    /// <summary>
    /// 标记菜单项已释放；重复释放是安全的。
    /// </summary>
    public void Dispose()
    {
        Interlocked.Exchange(ref _isDisposed, 1);
    }
}

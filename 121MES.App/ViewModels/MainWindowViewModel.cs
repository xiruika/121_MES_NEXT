using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mes121.App.Services;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;

namespace Mes121.App.ViewModels;

/// <summary>
/// 协调主窗口的插件菜单、插件内容区域和少量窗口状态。
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly ILogService _logService;
    private int _isDisposed;

    /// <summary>
    /// 创建主窗口 ViewModel。
    /// </summary>
    /// <param name="pluginManager">现有插件服务，负责加载、注册和生命周期。</param>
    /// <param name="logService">日志服务。</param>
    /// <param name="configService">现有配置服务，用于保存插件界面移除状态。</param>
    public MainWindowViewModel(
        PluginManager pluginManager,
        ILogService logService,
        IConfigService? configService = null)
    {
        ArgumentNullException.ThrowIfNull(pluginManager);
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));

        PluginMenu = new PluginMenuViewModel(
            pluginManager,
            logService,
            configService);
        PluginContent = new PluginContentViewModel(logService);

        PluginMenu.SelectedPluginChanged += OnSelectedPluginChanged;
        PluginMenu.SelectInitialPlugin();
    }

    /// <summary>获取主窗口标题。</summary>
    [ObservableProperty]
    private string _title = "121MES 制造执行系统";

    /// <summary>获取或设置主界面运行状态文本。</summary>
    [ObservableProperty]
    private string _status = "运行中";

    /// <summary>获取或设置主界面是否处于运行状态。</summary>
    [ObservableProperty]
    private bool _isRunning = true;

    /// <summary>获取当前选中插件界面是否允许移除。</summary>
    [ObservableProperty]
    private bool _canRemoveSelectedPluginView;

    /// <summary>获取插件菜单 ViewModel。</summary>
    public PluginMenuViewModel PluginMenu { get; }

    /// <summary>获取插件内容区域 ViewModel。</summary>
    public PluginContentViewModel PluginContent { get; }

    /// <summary>
    /// 停止并注销当前插件，然后移除其页面；左侧菜单项保持不变。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRemoveSelectedPluginView))]
    private async Task RemoveSelectedPluginViewAsync()
    {
        var plugin = PluginMenu.SelectedPlugin;
        if (plugin is null || !PluginContent.Contains(plugin))
        {
            return;
        }

        if (!await PluginMenu.DeactivateSelectedPluginAsync(plugin))
        {
            UpdateCanRemoveSelectedPluginView();
            return;
        }

        PluginContent.RemovePlugin(plugin);
        UpdateCanRemoveSelectedPluginView();
    }

    /// <summary>
    /// 切换主界面运行状态。
    /// </summary>
    [RelayCommand]
    private void ToggleStatus()
    {
        IsRunning = !IsRunning;
        Status = IsRunning ? "运行中" : "已停止";
        _logService.Info($"系统状态已切换为：{Status}");
    }

    /// <summary>
    /// 取消插件选择和内容协调事件；重复释放是安全的。
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
        {
            return;
        }

        PluginMenu.SelectedPluginChanged -= OnSelectedPluginChanged;
        PluginMenu.Dispose();
    }

    partial void OnCanRemoveSelectedPluginViewChanged(bool value)
    {
        RemoveSelectedPluginViewCommand.NotifyCanExecuteChanged();
    }

    private void OnSelectedPluginChanged(
        object? sender,
        PluginSelectionChangedEventArgs eventArgs)
    {
        if (Volatile.Read(ref _isDisposed) != 0)
        {
            return;
        }

        PluginContent.ShowPlugin(eventArgs.Plugin);
        UpdateCanRemoveSelectedPluginView();
    }

    private void UpdateCanRemoveSelectedPluginView()
    {
        CanRemoveSelectedPluginView =
            PluginContent.Contains(PluginMenu.SelectedPlugin);
    }
}

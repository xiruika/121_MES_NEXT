using CommunityToolkit.Mvvm.Input;
using Mes121.App.Services;
using Mes121.Contracts;
using Mes121.Contracts.Logging;

namespace Mes121.App.ViewModels;

/// <summary>
/// 管理主窗口插件菜单、插件界面和停止操作。
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly PluginManager _pluginManager;
    private readonly ILogService _logService;
    private readonly Dictionary<IPlugin, object> _pluginContents = [];

    private bool _isRunning = true;
    private string _status = "运行中";
    private IPlugin? _selectedPlugin;
    private object _selectedPluginContent;
    private PluginStatus? _selectedPluginStatus;
    private string? _selectedPluginError;
    private bool _canStopSelectedPlugin;
    private bool _canRemoveSelectedPluginView;

    /// <summary>
    /// 创建主窗口 ViewModel，并自动生成插件菜单。
    /// </summary>
    /// <param name="pluginManager">提供插件查询、停止和状态信息。</param>
    /// <param name="logService">用于记录插件界面加载失败。</param>
    public MainWindowViewModel(PluginManager pluginManager, ILogService logService)
    {
        _pluginManager = pluginManager ?? throw new ArgumentNullException(nameof(pluginManager));
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));

        PluginItems = pluginManager
            .GetAllPlugins()
            .OrderBy(plugin => plugin.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        _selectedPluginContent = new PluginContentPlaceholder(
            PluginItems.Count == 0
                ? "未发现插件，请检查程序目录下的 Plugins 文件夹。"
                : "请选择插件。");

        if (PluginItems.Count > 0)
        {
            SelectedPlugin = PluginItems[0];
        }
    }

    /// <summary>
    /// 获取系统名称。
    /// </summary>
    public string SystemName { get; } = "121MES 制造执行系统";

    /// <summary>
    /// 获取左侧插件菜单数据。
    /// </summary>
    public IReadOnlyList<IPlugin> PluginItems { get; }

    /// <summary>
    /// 获取是否存在可用插件。
    /// </summary>
    public bool HasPlugins => PluginItems.Count > 0;

    /// <summary>
    /// 获取或设置当前选中的插件。
    /// </summary>
    public IPlugin? SelectedPlugin
    {
        get => _selectedPlugin;
        set
        {
            if (!SetProperty(ref _selectedPlugin, value))
            {
                return;
            }

            UpdateSelectedPluginContent();
            RefreshSelectedPluginState();
        }
    }

    /// <summary>
    /// 获取右侧 ContentControl 当前显示的内容。
    /// </summary>
    public object SelectedPluginContent
    {
        get => _selectedPluginContent;
        private set => SetProperty(ref _selectedPluginContent, value);
    }

    /// <summary>
    /// 获取当前选中插件的运行状态。
    /// </summary>
    public PluginStatus? SelectedPluginStatus
    {
        get => _selectedPluginStatus;
        private set
        {
            if (SetProperty(ref _selectedPluginStatus, value))
            {
                OnPropertyChanged(nameof(SelectedPluginStatusText));
            }
        }
    }

    /// <summary>
    /// 获取当前插件状态的中文文本。
    /// </summary>
    public string SelectedPluginStatusText => _selectedPluginStatus switch
    {
        PluginStatus.Loaded => "已加载",
        PluginStatus.Starting => "启动中",
        PluginStatus.Running => "运行中",
        PluginStatus.Stopping => "停止中",
        PluginStatus.Stopped => "已停止",
        PluginStatus.Faulted => "故障",
        _ => "未选择"
    };

    /// <summary>
    /// 获取当前选中插件最近一次失败信息。
    /// </summary>
    public string? SelectedPluginError
    {
        get => _selectedPluginError;
        private set
        {
            if (SetProperty(ref _selectedPluginError, value))
            {
                OnPropertyChanged(nameof(SelectedPluginErrorMessage));
            }
        }
    }

    /// <summary>
    /// 获取适合界面显示的错误摘要。
    /// </summary>
    public string? SelectedPluginErrorMessage =>
        string.IsNullOrWhiteSpace(_selectedPluginError)
            ? null
            : _selectedPluginError
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();

    /// <summary>
    /// 获取当前选中插件是否允许停止。
    /// </summary>
    public bool CanStopSelectedPlugin
    {
        get => _canStopSelectedPlugin;
        private set => SetProperty(ref _canStopSelectedPlugin, value);
    }

    /// <summary>
    /// 获取当前选中插件界面是否允许移除。
    /// </summary>
    public bool CanRemoveSelectedPluginView
    {
        get => _canRemoveSelectedPluginView;
        private set => SetProperty(ref _canRemoveSelectedPluginView, value);
    }

    /// <summary>
    /// 获取或设置主界面运行状态文本。
    /// </summary>
    public string Status
    {
        get => _status;
        set => SetProperty(ref _status, value);
    }

    /// <summary>
    /// 停止当前选中插件并刷新状态和错误信息。
    /// </summary>
    [RelayCommand]
    private async Task StopSelectedPluginAsync()
    {
        var plugin = _selectedPlugin;
        if (plugin is null)
        {
            return;
        }

        await _pluginManager.StopPluginAsync(plugin.Id);
        RefreshSelectedPluginState();
    }

    /// <summary>
    /// 移除当前插件已缓存的界面引用，不卸载插件 DLL。
    /// </summary>
    [RelayCommand]
    private void RemoveSelectedPluginView()
    {
        var plugin = _selectedPlugin;
        if (plugin is null
            || _pluginManager.GetPluginStatus(plugin.Id) != PluginStatus.Stopped)
        {
            return;
        }

        _pluginContents.Remove(plugin);
        SelectedPluginContent = new PluginContentPlaceholder(
            $"插件“{plugin.Name}”的界面已移除；插件 DLL 仍保持加载。");
        RefreshSelectedPluginState();
    }

    /// <summary>
    /// 切换主界面运行状态。
    /// </summary>
    [RelayCommand]
    private void ToggleStatus()
    {
        _isRunning = !_isRunning;
        Status = _isRunning ? "运行中" : "已停止";
        _logService.Info($"系统状态已切换为：{Status}");
    }

    private void RefreshSelectedPluginState()
    {
        if (_selectedPlugin is null)
        {
            SelectedPluginStatus = null;
            SelectedPluginError = null;
            CanStopSelectedPlugin = false;
            CanRemoveSelectedPluginView = false;
            return;
        }

        var status = _pluginManager.GetPluginStatus(_selectedPlugin.Id);
        SelectedPluginStatus = status;
        SelectedPluginError = _pluginManager.GetPluginError(_selectedPlugin.Id);
        CanStopSelectedPlugin = status is
            PluginStatus.Loaded or
            PluginStatus.Running or
            PluginStatus.Faulted;
        CanRemoveSelectedPluginView =
            status == PluginStatus.Stopped
            && _pluginContents.ContainsKey(_selectedPlugin);
    }

    private void UpdateSelectedPluginContent()
    {
        if (_selectedPlugin is null)
        {
            SelectedPluginContent = new PluginContentPlaceholder("请选择插件。");
            return;
        }

        if (_pluginContents.TryGetValue(_selectedPlugin, out var cachedContent))
        {
            SelectedPluginContent = cachedContent;
            return;
        }

        if (_pluginManager.GetPluginStatus(_selectedPlugin.Id) == PluginStatus.Stopped)
        {
            SelectedPluginContent = new PluginContentPlaceholder(
                $"插件“{_selectedPlugin.Name}”已停止，界面未重新创建。");
            return;
        }

        object content;
        try
        {
            var view = _selectedPlugin.CreateView();
            content = view is null
                ? new PluginContentPlaceholder(
                    $"插件“{_selectedPlugin.Name}”未提供可显示的界面。")
                : view;
        }
        catch (NotSupportedException)
        {
            content = new PluginContentPlaceholder(
                $"插件“{_selectedPlugin.Name}”未提供可显示的界面。");
        }
        catch (NotImplementedException)
        {
            content = new PluginContentPlaceholder(
                $"插件“{_selectedPlugin.Name}”未提供可显示的界面。");
        }
        catch (Exception exception)
        {
            _logService.Error(
                $"创建插件“{_selectedPlugin.Name}”界面失败。",
                exception);
            content = new PluginContentPlaceholder(
                $"插件“{_selectedPlugin.Name}”界面加载失败，请查看日志。");
        }

        _pluginContents[_selectedPlugin] = content;
        SelectedPluginContent = content;
    }
}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Mes121.App.Services;
using Mes121.Contracts;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;

namespace Mes121.App.ViewModels;

/// <summary>
/// 管理主窗口插件菜单、多个插件界面和停止操作。
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private const string DisabledPluginIdsConfigKey = "Plugins.DisabledIds";

    private readonly PluginManager _pluginManager;
    private readonly ILogService _logService;
    private readonly IConfigService? _configService;
    private readonly Dictionary<IPlugin, PluginContentViewItem> _pluginContentLookup = [];
    private readonly HashSet<string> _disabledPluginIds =
        new(StringComparer.OrdinalIgnoreCase);

    private bool _isRunning = true;
    private string _status = "运行中";
    private IPlugin? _selectedPlugin;
    private PluginStatus? _selectedPluginStatus;
    private string? _selectedPluginError;
    private bool _canStopSelectedPlugin;
    private bool _canRemoveSelectedPluginView;

    /// <summary>
    /// 创建主窗口 ViewModel，并将所有已加载插件界面加入 ContentControl。
    /// </summary>
    /// <param name="pluginManager">提供插件查询、停止和状态信息。</param>
    /// <param name="logService">用于记录插件界面加载失败。</param>
    /// <param name="configService">可选的配置服务，用于保存已移除的插件界面 Id。</param>
    public MainWindowViewModel(
        PluginManager pluginManager,
        ILogService logService,
        IConfigService? configService = null)
    {
        _pluginManager = pluginManager ?? throw new ArgumentNullException(nameof(pluginManager));
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
        _configService = configService;

        LoadDisabledPluginIds();

        PluginItems = new ObservableCollection<IPlugin>(
            pluginManager
                .GetAllPlugins()
                .OrderBy(plugin => plugin.Name, StringComparer.CurrentCultureIgnoreCase));

        foreach (var plugin in PluginItems)
        {
            if (!_disabledPluginIds.Contains(plugin.Id))
            {
                AddPluginContent(plugin);
                continue;
            }

            if (!_pluginManager.DeactivateLoadedPlugin(plugin.Id))
            {
                _logService.Error($"无法停用已移除的插件：{plugin.Name}（{plugin.Id}）");
            }
        }

        var firstVisiblePlugin = PluginItems.FirstOrDefault(
            plugin => !_disabledPluginIds.Contains(plugin.Id));
        if (firstVisiblePlugin is not null)
        {
            SelectedPlugin = firstVisiblePlugin;
        }
    }

    /// <summary>
    /// 获取系统名称。
    /// </summary>
    public string SystemName { get; } = "121MES 制造执行系统";

    /// <summary>
    /// 获取左侧插件菜单数据。
    /// </summary>
    public ObservableCollection<IPlugin> PluginItems { get; }

    /// <summary>
    /// 获取 ContentControl 中当前已添加的插件界面。
    /// </summary>
    public ObservableCollection<PluginContentViewItem> PluginContents { get; } = [];

    /// <summary>
    /// 获取是否存在插件菜单项。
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
            if (value is not null
                && _pluginManager.GetPluginStatus(value.Id) is null
                && !_pluginManager.AddPlugin(value))
            {
                _logService.Error($"无法重新添加插件：{value.Name}（{value.Id}）");
                return;
            }

            if (!SetProperty(ref _selectedPlugin, value))
            {
                return;
            }

            if (value is not null)
            {
                AddPluginContent(value);
                PersistPluginViewEnabled(value.Id);
            }

            RefreshSelectedPluginState();
        }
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
    /// 停止并注销当前插件，从 ContentControl 移除其界面，但保留左侧菜单项。
    /// </summary>
    [RelayCommand]
    private async Task RemoveSelectedPluginViewAsync()
    {
        var plugin = _selectedPlugin;
        if (plugin is null || !_pluginContentLookup.TryGetValue(plugin, out var contentItem))
        {
            return;
        }

        if (!await _pluginManager.RemovePluginAsync(plugin.Id))
        {
            RefreshSelectedPluginState();
            return;
        }

        _pluginContentLookup.Remove(plugin);
        PluginContents.Remove(contentItem);
        OnPropertyChanged(nameof(HasPluginContents));
        PersistPluginViewDisabled(plugin.Id);

        // 清空选择后再次点击左侧菜单，可以重新创建并添加该插件界面。
        SelectedPlugin = null;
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

    /// <summary>
    /// 获取 ContentControl 中是否存在插件界面。
    /// </summary>
    public bool HasPluginContents => PluginContents.Count > 0;

    private void LoadDisabledPluginIds()
    {
        if (_configService is null)
        {
            return;
        }

        var rawValue = _configService.GetString(DisabledPluginIdsConfigKey, string.Empty);
        foreach (var id in rawValue.Split(
                     [',', ';'],
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            _disabledPluginIds.Add(id);
        }
    }

    private void PersistPluginViewEnabled(string pluginId)
    {
        if (_configService is null || !_disabledPluginIds.Remove(pluginId))
        {
            return;
        }

        SaveDisabledPluginIds();
    }

    private void PersistPluginViewDisabled(string pluginId)
    {
        if (_configService is null || !_disabledPluginIds.Add(pluginId))
        {
            return;
        }

        SaveDisabledPluginIds();
    }

    private void SaveDisabledPluginIds()
    {
        var value = string.Join(
            ',',
            _disabledPluginIds.OrderBy(id => id, StringComparer.OrdinalIgnoreCase));

        if (!_configService!.SaveString(DisabledPluginIdsConfigKey, value))
        {
            _logService.Error("保存已移除插件界面状态失败。");
        }
    }

    private void AddPluginContent(IPlugin plugin)
    {
        if (_pluginContentLookup.ContainsKey(plugin))
        {
            return;
        }

        object content;
        try
        {
            var view = plugin.CreateView();
            content = view is null
                ? new PluginContentPlaceholder(
                    $"插件“{plugin.Name}”未提供可显示的界面。")
                : view;
        }
        catch (NotSupportedException)
        {
            content = new PluginContentPlaceholder(
                $"插件“{plugin.Name}”未提供可显示的界面。");
        }
        catch (NotImplementedException)
        {
            content = new PluginContentPlaceholder(
                $"插件“{plugin.Name}”未提供可显示的界面。");
        }
        catch (Exception exception)
        {
            _logService.Error($"创建插件“{plugin.Name}”界面失败。", exception);
            content = new PluginContentPlaceholder(
                $"插件“{plugin.Name}”界面加载失败，请查看日志。");
        }

        var contentItem = new PluginContentViewItem(plugin, content);
        _pluginContentLookup[plugin] = contentItem;
        PluginContents.Add(contentItem);
        OnPropertyChanged(nameof(HasPluginContents));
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
        CanRemoveSelectedPluginView = _pluginContentLookup.ContainsKey(_selectedPlugin);
    }
}

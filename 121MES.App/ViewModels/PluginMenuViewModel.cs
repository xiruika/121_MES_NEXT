using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mes121.Contracts;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;

namespace Mes121.App.ViewModels;

/// <summary>
/// 管理插件菜单数据、选择状态和插件活动启停。
/// </summary>
public sealed partial class PluginMenuViewModel : ObservableObject, IDisposable
{
    private const string DisabledPluginIdsConfigKey = "Plugins.DisabledIds";

    private readonly IPluginService _pluginService;
    private readonly ILogService _logService;
    private readonly IConfigService? _configService;
    private readonly Dispatcher _dispatcher;
    private readonly Dictionary<string, PluginMenuItemViewModel> _menuItemsById =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _disabledPluginIds =
        new(StringComparer.OrdinalIgnoreCase);

    private int _isDisposed;

    /// <summary>
    /// 创建插件菜单并读取上次保存的插件活动状态。
    /// </summary>
    /// <param name="pluginService">提供插件查询、状态和启停。</param>
    /// <param name="logService">用于记录菜单操作失败。</param>
    /// <param name="configService">可选的配置服务，用于保存被移除的插件界面 Id。</param>
    public PluginMenuViewModel(
        IPluginService pluginService,
        ILogService logService,
        IConfigService? configService = null)
    {
        _pluginService = pluginService
            ?? throw new ArgumentNullException(nameof(pluginService));
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
        _configService = configService;
        _dispatcher = Dispatcher.CurrentDispatcher;

        LoadDisabledPluginIds();

        foreach (var plugin in pluginService
                     .GetAllPlugins()
                     .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var menuItem = new PluginMenuItemViewModel(pluginService, plugin);
            menuItem.PropertyChanged += OnMenuItemPropertyChanged;
            PluginItems.Add(menuItem);
            _menuItemsById.Add(menuItem.Id, menuItem);

            if (!_disabledPluginIds.Contains(menuItem.Id))
            {
                continue;
            }

            if (!_pluginService.DeactivateLoadedPlugin(menuItem.Id))
            {
                _logService.Error($"无法停用已移除的插件：{menuItem.Name}（{menuItem.Id}）");
            }

            menuItem.RefreshStatus();
        }

        _pluginService.PluginStatusChanged += OnPluginStatusChanged;

        // 补齐创建菜单项与完成订阅之间可能发生的状态变化。
        foreach (var menuItem in PluginItems)
        {
            menuItem.RefreshStatus();
        }
    }

    /// <summary>当当前选中的插件发生变化时发生。</summary>
    public event EventHandler<PluginSelectionChangedEventArgs>? SelectedPluginChanged;

    /// <summary>获取左侧插件菜单数据。</summary>
    public ObservableCollection<PluginMenuItemViewModel> PluginItems { get; } = [];

    /// <summary>获取是否存在插件菜单项。</summary>
    public bool HasPlugins => PluginItems.Count > 0;

    /// <summary>获取或设置当前选中的插件。</summary>
    [ObservableProperty]
    private IPlugin? _selectedPlugin;

    /// <summary>获取当前选中插件的显示名称。</summary>
    [ObservableProperty]
    private string _selectedPluginName = "暂无选中插件";

    /// <summary>获取当前选中插件的运行状态。</summary>
    [ObservableProperty]
    private PluginStatus? _selectedPluginStatus;

    /// <summary>获取当前插件状态的中文文本。</summary>
    [ObservableProperty]
    private string _selectedPluginStatusText = "未选择";

    /// <summary>获取当前选中插件最近一次失败信息。</summary>
    [ObservableProperty]
    private string? _selectedPluginError;

    /// <summary>获取适合界面显示的错误摘要。</summary>
    [ObservableProperty]
    private string? _selectedPluginErrorMessage;

    /// <summary>获取当前选中插件是否允许启动。</summary>
    [ObservableProperty]
    private bool _canStartSelectedPlugin;

    /// <summary>获取当前选中插件是否允许停止。</summary>
    [ObservableProperty]
    private bool _canStopSelectedPlugin;

    /// <summary>
    /// 选择第一个未被移除的插件。
    /// </summary>
    public void SelectInitialPlugin()
    {
        if (Volatile.Read(ref _isDisposed) != 0)
        {
            return;
        }

        SelectedPlugin = PluginItems
            .FirstOrDefault(item => !_disabledPluginIds.Contains(item.Id))
            ?.Plugin;
    }

    /// <summary>
    /// 选择指定插件。
    /// </summary>
    /// <param name="plugin">需要选择的插件；null 表示清空选择。</param>
    [RelayCommand]
    private void SelectPlugin(IPlugin? plugin)
    {
        SelectedPlugin = plugin;
    }

    /// <summary>
    /// 启动当前选中插件并刷新状态和错误信息。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStartSelectedPlugin))]
    private async Task StartSelectedPluginAsync()
    {
        var plugin = SelectedPlugin;
        if (plugin is null)
        {
            return;
        }

        await _pluginService.StartPluginAsync(plugin.Id);
        RefreshSelectedPluginStateFromService(plugin);
    }

    /// <summary>
    /// 停止当前选中插件并刷新状态和错误信息。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStopSelectedPlugin))]
    private async Task StopSelectedPluginAsync()
    {
        var plugin = SelectedPlugin;
        if (plugin is null)
        {
            return;
        }

        await _pluginService.StopPluginAsync(plugin.Id);
        RefreshSelectedPluginStateFromService(plugin);
    }

    /// <summary>
    /// 停止并注销插件活动功能，但保留对应菜单项。
    /// </summary>
    /// <param name="plugin">需要停用活动功能的插件。</param>
    /// <returns>插件已成功停止并注销时返回 true。</returns>
    public async Task<bool> DeactivateSelectedPluginAsync(IPlugin plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);

        if (!_menuItemsById.TryGetValue(plugin.Id, out var menuItem))
        {
            return false;
        }

        if (!await _pluginService.RemovePluginAsync(plugin.Id))
        {
            menuItem.RefreshStatus();
            RefreshSelectedPluginState(plugin);
            return false;
        }

        menuItem.RefreshStatus();
        PersistPluginViewDisabled(plugin.Id);

        if (ReferenceEquals(SelectedPlugin, plugin))
        {
            SelectedPlugin = null;
        }

        return true;
    }

    /// <summary>
    /// 取消菜单状态和插件状态订阅；重复释放是安全的。
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
        {
            return;
        }

        _pluginService.PluginStatusChanged -= OnPluginStatusChanged;

        foreach (var menuItem in PluginItems)
        {
            menuItem.PropertyChanged -= OnMenuItemPropertyChanged;
            menuItem.Dispose();
        }
    }

    partial void OnSelectedPluginChanged(IPlugin? value)
    {
        if (Volatile.Read(ref _isDisposed) != 0)
        {
            return;
        }

        if (value is not null)
        {
            if (!_menuItemsById.TryGetValue(value.Id, out var menuItem))
            {
                _logService.Error($"插件不在菜单中，无法选择：{value.Name}（{value.Id}）");
                SelectedPlugin = null;
                return;
            }

            if (_pluginService.GetPluginStatus(value.Id) is null
                && !_pluginService.AddPlugin(value))
            {
                _logService.Error($"无法重新添加插件：{value.Name}（{value.Id}）");
                SelectedPlugin = null;
                return;
            }

            menuItem.RefreshStatus();
            PersistPluginViewEnabled(value.Id);
        }

        RefreshSelectedPluginState(value);
        SelectedPluginChanged?.Invoke(
            this,
            new PluginSelectionChangedEventArgs(value));
    }

    partial void OnCanStopSelectedPluginChanged(bool value)
    {
        StopSelectedPluginCommand.NotifyCanExecuteChanged();
    }

    partial void OnCanStartSelectedPluginChanged(bool value)
    {
        StartSelectedPluginCommand.NotifyCanExecuteChanged();
    }

    private void OnPluginStatusChanged(
        object? sender,
        PluginStatusChangedEventArgs eventArgs)
    {
        if (Volatile.Read(ref _isDisposed) != 0
            || !_menuItemsById.ContainsKey(eventArgs.PluginId))
        {
            return;
        }

        QueueStatusUpdate(
            eventArgs.PluginId,
            eventArgs.NewStatus,
            eventArgs.ErrorMessage);
    }

    private void QueueStatusUpdate(
        string pluginId,
        PluginStatus status,
        string? errorMessage)
    {
        if (_dispatcher.CheckAccess())
        {
            ApplyStatus(pluginId, status, errorMessage);
            return;
        }

        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
        {
            return;
        }

        try
        {
            _dispatcher.BeginInvoke(
                DispatcherPriority.DataBind,
                new Action(() => ApplyStatus(pluginId, status, errorMessage)));
        }
        catch (InvalidOperationException)
        {
            // 应用正在关闭时 Dispatcher 可能拒绝新的回调。
        }
    }

    private void ApplyStatus(
        string pluginId,
        PluginStatus status,
        string? errorMessage)
    {
        if (Volatile.Read(ref _isDisposed) != 0
            || !_menuItemsById.TryGetValue(pluginId, out var menuItem))
        {
            return;
        }

        menuItem.ApplyStatus(status, errorMessage);
    }

    private void OnMenuItemPropertyChanged(
        object? sender,
        PropertyChangedEventArgs eventArgs)
    {
        if (Volatile.Read(ref _isDisposed) != 0
            || SelectedPlugin is null
            || sender is not PluginMenuItemViewModel menuItem
            || !string.Equals(
                menuItem.Id,
                SelectedPlugin.Id,
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (eventArgs.PropertyName is
            nameof(PluginMenuItemViewModel.Status) or
            nameof(PluginMenuItemViewModel.ErrorMessage))
        {
            RefreshSelectedPluginState(SelectedPlugin);
        }
    }

    private void RefreshSelectedPluginState(IPlugin? plugin)
    {
        if (plugin is null
            || !_menuItemsById.TryGetValue(plugin.Id, out var menuItem))
        {
            SelectedPluginName = "暂无选中插件";
            SelectedPluginStatus = null;
            SelectedPluginStatusText = "未选择";
            SelectedPluginError = null;
            SelectedPluginErrorMessage = null;
            CanStartSelectedPlugin = false;
            CanStopSelectedPlugin = false;
            return;
        }

        SelectedPluginName = menuItem.Name;
        SelectedPluginStatus = menuItem.Status;
        SelectedPluginStatusText = menuItem.StatusText;
        SelectedPluginError = menuItem.ErrorMessage;
        SelectedPluginErrorMessage = CreateErrorSummary(menuItem.ErrorMessage);
        CanStartSelectedPlugin = menuItem.Status is
            PluginStatus.Loaded or
            PluginStatus.Stopped or
            PluginStatus.Faulted;
        CanStopSelectedPlugin = menuItem.Status is
            PluginStatus.Loaded or
            PluginStatus.Running or
            PluginStatus.Faulted;
    }

    private void RefreshSelectedPluginStateFromService(IPlugin plugin)
    {
        if (_dispatcher.CheckAccess())
        {
            RefreshSelectedPluginStateFromServiceCore(plugin);
            return;
        }

        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
        {
            return;
        }

        try
        {
            _dispatcher.BeginInvoke(
                DispatcherPriority.DataBind,
                new Action(() => RefreshSelectedPluginStateFromServiceCore(plugin)));
        }
        catch (InvalidOperationException)
        {
            // 应用正在关闭时 Dispatcher 可能拒绝新的回调。
        }
    }

    private void RefreshSelectedPluginStateFromServiceCore(IPlugin plugin)
    {
        if (Volatile.Read(ref _isDisposed) != 0)
        {
            return;
        }

        if (_menuItemsById.TryGetValue(plugin.Id, out var menuItem))
        {
            menuItem.RefreshStatus();
        }

        if (SelectedPlugin is not null
            && string.Equals(
                SelectedPlugin.Id,
                plugin.Id,
                StringComparison.OrdinalIgnoreCase))
        {
            RefreshSelectedPluginState(SelectedPlugin);
        }
    }

    private void LoadDisabledPluginIds()
    {
        if (_configService is null)
        {
            return;
        }

        var rawValue = _configService.GetString(
            DisabledPluginIdsConfigKey,
            string.Empty);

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

    private static string? CreateErrorSummary(string? error)
    {
        return string.IsNullOrWhiteSpace(error)
            ? null
            : error
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();
    }
}

/// <summary>
/// 描述插件菜单选择变化。
/// </summary>
/// <param name="plugin">新的选中插件；null 表示未选择。</param>
public sealed class PluginSelectionChangedEventArgs(IPlugin? plugin) : EventArgs
{
    /// <summary>获取新的选中插件。</summary>
    public IPlugin? Plugin { get; } = plugin;
}

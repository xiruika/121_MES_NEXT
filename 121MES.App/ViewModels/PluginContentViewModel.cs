using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Mes121.Contracts;
using Mes121.Contracts.Logging;

namespace Mes121.App.ViewModels;

/// <summary>
/// 管理插件视图的创建、缓存、选择和移除。
/// </summary>
public sealed partial class PluginContentViewModel : ObservableObject
{
    private readonly ILogService _logService;
    private readonly Dictionary<string, PluginContentViewItem> _contentsById =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 创建插件内容区域 ViewModel。
    /// </summary>
    /// <param name="logService">用于记录插件视图创建失败。</param>
    public PluginContentViewModel(ILogService logService)
    {
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
    }

    /// <summary>获取已创建的插件视图。</summary>
    public ObservableCollection<PluginContentViewItem> PluginContents { get; } = [];

    /// <summary>获取当前显示的插件视图。</summary>
    [ObservableProperty]
    private PluginContentViewItem? _selectedContent;

    /// <summary>获取是否存在已创建的插件视图。</summary>
    public bool HasPluginContents => PluginContents.Count > 0;

    /// <summary>获取是否存在当前显示的插件视图。</summary>
    public bool HasSelectedContent => SelectedContent is not null;

    /// <summary>
    /// 显示指定插件；视图尚未创建时先创建，已创建时直接复用。
    /// </summary>
    /// <param name="plugin">需要显示的插件；为 null 时清空内容区域。</param>
    /// <returns>当前显示的插件视图；没有插件时为 null。</returns>
    public PluginContentViewItem? ShowPlugin(IPlugin? plugin)
    {
        if (plugin is null)
        {
            SelectedContent = null;
            return null;
        }

        if (!_contentsById.TryGetValue(plugin.Id, out var contentItem))
        {
            contentItem = CreateContentItem(plugin);
            _contentsById.Add(plugin.Id, contentItem);
            PluginContents.Add(contentItem);
            OnPropertyChanged(nameof(HasPluginContents));
        }

        SelectedContent = contentItem;
        return contentItem;
    }

    /// <summary>
    /// 判断指定插件是否已有缓存视图。
    /// </summary>
    /// <param name="plugin">需要检查的插件。</param>
    /// <returns>已有缓存视图时返回 true。</returns>
    public bool Contains(IPlugin? plugin)
    {
        return plugin is not null
            && _contentsById.ContainsKey(plugin.Id);
    }

    /// <summary>
    /// 移除指定插件的缓存视图。
    /// </summary>
    /// <param name="plugin">需要移除视图的插件。</param>
    /// <returns>实际移除视图时返回 true。</returns>
    public bool RemovePlugin(IPlugin plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);

        if (!_contentsById.Remove(plugin.Id, out var contentItem))
        {
            return false;
        }

        PluginContents.Remove(contentItem);
        OnPropertyChanged(nameof(HasPluginContents));

        if (ReferenceEquals(SelectedContent, contentItem))
        {
            SelectedContent = null;
        }

        return true;
    }

    partial void OnSelectedContentChanged(PluginContentViewItem? value)
    {
        OnPropertyChanged(nameof(HasSelectedContent));
    }

    private PluginContentViewItem CreateContentItem(IPlugin plugin)
    {
        object content;
        try
        {
            var view = plugin.CreateView();
            content = view is null
                ? CreateFallbackContent(
                    $"插件“{plugin.Name}”未提供可显示的界面。")
                : view;
        }
        catch (NotSupportedException)
        {
            content = CreateFallbackContent(
                $"插件“{plugin.Name}”未提供可显示的界面。");
        }
        catch (NotImplementedException)
        {
            content = CreateFallbackContent(
                $"插件“{plugin.Name}”未提供可显示的界面。");
        }
        catch (Exception exception)
        {
            _logService.Error($"创建插件“{plugin.Name}”界面失败。", exception);
            content = CreateFallbackContent(
                $"插件“{plugin.Name}”界面加载失败，请查看日志。");
        }

        return new PluginContentViewItem(plugin, content);
    }

    private static FrameworkElement CreateFallbackContent(string message)
    {
        var panel = new StackPanel
        {
            MaxWidth = 480,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        panel.Children.Add(
            new TextBlock
            {
                Text = "插件界面",
                HorizontalAlignment = HorizontalAlignment.Center,
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x17, 0x32, 0x4D))
            });
        panel.Children.Add(
            new TextBlock
            {
                Margin = new Thickness(0, 12, 0, 0),
                Text = message,
                HorizontalAlignment = HorizontalAlignment.Center,
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(0x7A, 0x8D, 0xA0)),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });

        return new Border
        {
            Padding = new Thickness(40),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(
                Color.FromRgb(0xDD, 0xE5, 0xEF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Child = panel
        };
    }
}

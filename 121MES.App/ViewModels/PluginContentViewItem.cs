using Mes121.Contracts;

namespace Mes121.App.ViewModels;

/// <summary>
/// 表示 ContentControl 工作区中的一个插件界面。
/// </summary>
internal sealed class PluginContentViewItem
{
    /// <summary>
    /// 创建插件界面条目。
    /// </summary>
    /// <param name="plugin">对应插件实例。</param>
    /// <param name="content">插件界面或占位内容。</param>
    public PluginContentViewItem(IPlugin plugin, object content)
    {
        Plugin = plugin;
        Content = content;
    }

    /// <summary>
    /// 获取对应插件。
    /// </summary>
    public IPlugin Plugin { get; }

    /// <summary>
    /// 获取插件菜单名称。
    /// </summary>
    public string PluginName => Plugin.Name;

    /// <summary>
    /// 获取需要显示的插件界面内容。
    /// </summary>
    public object Content { get; }
}

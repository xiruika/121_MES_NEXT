using System.Windows;

namespace Mes121.Contracts;

/// <summary>
/// 应用插件需要实现的公共契约。
/// </summary>
public interface IPlugin
{
    /// <summary>
    /// 插件的唯一标识。
    /// </summary>
    string Id { get; }

    /// <summary>
    /// 插件名称，用于主窗口插件菜单。
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 创建插件界面。
    /// </summary>
    FrameworkElement CreateView();

    /// <summary>
    /// 异步启动插件，并响应取消请求。
    /// </summary>
    Task StartAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 异步停止插件。
    /// </summary>
    Task StopAsync();
}

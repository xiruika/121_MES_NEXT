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
    /// 指示宿主是否应在应用启动完成后自动启动此插件。
    /// </summary>
    /// <remarks>
    /// 常驻后台任务或设备通信插件通常应返回 <see langword="true"/>；
    /// 仅供用户操作的界面插件和系统设置界面通常应返回 <see langword="false"/>。
    /// 宿主可以配置覆盖该默认值。
    /// </remarks>
    bool AutoStart { get; }

    /// <summary>
    /// 初始化插件并注入宿主提供的基础能力。
    /// </summary>
    /// <param name="context">插件上下文。</param>
    void Initialize(IPluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
    }

    /// <summary>
    /// 创建插件界面；纯后台插件不需要提供界面。
    /// </summary>
    /// <returns>插件界面；返回 <see langword="null"/> 表示无界面。</returns>
    FrameworkElement? CreateView()
    {
        return null;
    }

    /// <summary>
    /// 异步启动插件。
    /// </summary>
    /// <param name="cancellationToken">
    /// 插件本次运行的长期生命周期令牌。插件应把该令牌传给后台任务和异步循环；
    /// 该令牌只会在宿主执行插件停止操作，或启动失败后的清理阶段取消。
    /// </param>
    /// <remarks>
    /// 调用方取消本次启动操作时，宿主会取消该运行令牌并调用 <see cref="StopAsync"/>，
    /// 以确保启动过程中创建的资源得到清理。
    /// </remarks>
    Task StartAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 异步停止插件。
    /// </summary>
    Task StopAsync();
}

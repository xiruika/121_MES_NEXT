namespace Mes121.App.Services;

/// <summary>
/// 描述一次插件运行状态变化。
/// </summary>
public sealed class PluginStatusChangedEventArgs : EventArgs
{
    /// <summary>
    /// 创建插件状态变化事件参数。
    /// </summary>
    /// <param name="pluginId">插件唯一 Id。</param>
    /// <param name="pluginName">插件名称。</param>
    /// <param name="oldStatus">变化前的状态。</param>
    /// <param name="newStatus">变化后的状态。</param>
    /// <param name="errorMessage">本次状态变化关联的失败信息。</param>
    public PluginStatusChangedEventArgs(
        string pluginId,
        string pluginName,
        PluginStatus oldStatus,
        PluginStatus newStatus,
        string? errorMessage)
    {
        PluginId = pluginId ?? throw new ArgumentNullException(nameof(pluginId));
        PluginName = pluginName ?? throw new ArgumentNullException(nameof(pluginName));
        OldStatus = oldStatus;
        NewStatus = newStatus;
        ErrorMessage = errorMessage;
    }

    /// <summary>获取插件唯一 Id。</summary>
    public string PluginId { get; }

    /// <summary>获取插件名称。</summary>
    public string PluginName { get; }

    /// <summary>获取变化前的状态。</summary>
    public PluginStatus OldStatus { get; }

    /// <summary>获取变化后的状态。</summary>
    public PluginStatus NewStatus { get; }

    /// <summary>获取本次状态变化关联的失败信息。</summary>
    public string? ErrorMessage { get; }
}

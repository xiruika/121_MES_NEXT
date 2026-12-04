namespace Mes121.App.Services;

/// <summary>
/// 插件运行时状态。
/// </summary>
public enum PluginStatus
{
    /// <summary>插件已加载，尚未启动。</summary>
    Loaded,

    /// <summary>插件正在启动。</summary>
    Starting,

    /// <summary>插件正在运行。</summary>
    Running,

    /// <summary>插件正在停止。</summary>
    Stopping,

    /// <summary>插件已停止。</summary>
    Stopped,

    /// <summary>插件启动或停止失败。</summary>
    Faulted
}

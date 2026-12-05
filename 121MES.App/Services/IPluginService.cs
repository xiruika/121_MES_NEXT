using Mes121.Contracts;

namespace Mes121.App.Services;

/// <summary>
/// 插件运行时状态。
/// </summary>
internal enum PluginStatus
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

/// <summary>
/// 描述一次插件运行状态变化。
/// </summary>
/// <param name="pluginId">插件唯一 Id。</param>
/// <param name="pluginName">插件名称。</param>
/// <param name="oldStatus">变化前的状态。</param>
/// <param name="newStatus">变化后的状态。</param>
/// <param name="errorMessage">本次状态变化关联的失败信息。</param>
internal sealed class PluginStatusChangedEventArgs(
    string pluginId,
    string pluginName,
    PluginStatus oldStatus,
    PluginStatus newStatus,
    string? errorMessage) : EventArgs
{
    /// <summary>获取插件唯一 Id。</summary>
    public string PluginId { get; } =
        pluginId ?? throw new ArgumentNullException(nameof(pluginId));

    /// <summary>获取插件名称。</summary>
    public string PluginName { get; } =
        pluginName ?? throw new ArgumentNullException(nameof(pluginName));

    /// <summary>获取变化前的状态。</summary>
    public PluginStatus OldStatus { get; } = oldStatus;

    /// <summary>获取变化后的状态。</summary>
    public PluginStatus NewStatus { get; } = newStatus;

    /// <summary>获取本次状态变化关联的失败信息。</summary>
    public string? ErrorMessage { get; } = errorMessage;
}

/// <summary>
/// 提供界面层所需的插件查询、生命周期和状态通知能力。
/// </summary>
internal interface IPluginService
{
    /// <summary>
    /// 当插件运行状态发生实际变化时发生。
    /// </summary>
    event EventHandler<PluginStatusChangedEventArgs>? PluginStatusChanged;

    /// <summary>
    /// 获取当前已注册的全部插件快照。
    /// </summary>
    /// <returns>插件实例快照；后续注册不会修改已返回的集合。</returns>
    IReadOnlyList<IPlugin> GetAllPlugins();

    /// <summary>
    /// 根据唯一 Id 查询插件；不存在时返回 null。
    /// </summary>
    /// <param name="id">插件的唯一 Id。</param>
    /// <returns>匹配的插件；Id 无效或不存在时返回 <see langword="null"/>。</returns>
    IPlugin? GetPluginById(string id);

    /// <summary>
    /// 获取指定插件的当前状态；插件不存在时返回 null。
    /// </summary>
    /// <param name="id">插件的唯一 Id。</param>
    /// <returns>插件当前状态；Id 无效或不存在时返回 <see langword="null"/>。</returns>
    PluginStatus? GetPluginStatus(string id);

    /// <summary>
    /// 获取指定插件最近一次启动或停止失败的详细信息。
    /// </summary>
    /// <param name="id">插件的唯一 Id。</param>
    /// <returns>失败详情；插件不存在、没有失败或成功后已清除时返回 null。</returns>
    string? GetPluginError(string id);

    /// <summary>
    /// 根据 Id 异步启动插件；重复启动不会再次执行插件启动方法。
    /// </summary>
    /// <param name="id">需要启动的插件 Id。</param>
    /// <param name="cancellationToken">控制本次启动操作及等待过程的取消令牌。</param>
    /// <returns>插件已运行或本次启动成功时为 <see langword="true"/>。</returns>
    Task<bool> StartPluginAsync(
        string id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 根据 Id 异步停止插件；重复停止是安全的。
    /// </summary>
    /// <param name="id">需要停止的插件 Id。</param>
    /// <returns>插件已停止或本次停止成功时为 <see langword="true"/>。</returns>
    Task<bool> StopPluginAsync(string id);

    /// <summary>
    /// 停止并从活动中移除指定插件。
    /// </summary>
    /// <param name="id">需要移除的插件 Id。</param>
    /// <returns>插件已停止并从活动中移除时为 <see langword="true"/>。</returns>
    Task<bool> RemovePluginAsync(string id);

    /// <summary>
    /// 重新注册一个空闲插件实例。
    /// </summary>
    /// <param name="plugin">需要重新添加的插件实例。</param>
    /// <returns>注册成功时返回 <see langword="true"/>；Id 无效或已存在时返回 <see langword="false"/>。</returns>
    bool AddPlugin(IPlugin plugin);

    /// <summary>
    /// 从活动中移除一个尚未启动的插件，不调用插件的停止方法。
    /// </summary>
    /// <param name="id">需要停用的插件 Id。</param>
    /// <returns>插件处于 <see cref="PluginStatus.Loaded"/> 并成功移除时为 <see langword="true"/>。</returns>
    bool DeactivateLoadedPlugin(string id);
}

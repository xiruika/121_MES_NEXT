using System.Collections.ObjectModel;
using Mes121.App.Services;
using Mes121.Contracts;

namespace Mes121.App.Services.Plugins;

/// <summary>
/// 线程安全地保存插件注册信息，并负责注册表查询和活动移除。
/// </summary>
internal sealed class PluginRegistry
{
    private readonly object _syncRoot = new();

    // Id 不区分大小写，避免仅大小写不同的重复插件被同时注册。
    private Dictionary<string, PluginRegistration> _plugins =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 获取全部注册信息的只读快照。
    /// </summary>
    /// <returns>注册信息数组；后续注册或移除不会修改该快照。</returns>
    public IReadOnlyList<PluginRegistration> GetAllRegistrations()
    {
        lock (_syncRoot)
        {
            return _plugins.Values.ToArray();
        }
    }

    /// <summary>
    /// 获取全部已注册插件的只读快照。
    /// </summary>
    /// <returns>插件实例数组；后续注册或移除不会修改该快照。</returns>
    public IReadOnlyList<IPlugin> GetAllPlugins()
    {
        lock (_syncRoot)
        {
            return _plugins.Values
                .Select(registration => registration.Plugin)
                .ToArray();
        }
    }

    /// <summary>
    /// 根据 Id 获取注册信息。
    /// </summary>
    /// <param name="id">插件唯一 Id。</param>
    /// <returns>匹配的注册信息；Id 无效或不存在时返回 null。</returns>
    public PluginRegistration? GetRegistration(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        lock (_syncRoot)
        {
            return _plugins.TryGetValue(id, out var registration)
                ? registration
                : null;
        }
    }

    /// <summary>
    /// 根据 Id 获取插件实例。
    /// </summary>
    /// <param name="id">插件唯一 Id。</param>
    /// <returns>匹配的插件；Id 无效或不存在时返回 null。</returns>
    public IPlugin? GetPluginById(string id)
    {
        return GetRegistration(id)?.Plugin;
    }

    /// <summary>
    /// 获取指定插件的当前状态。
    /// </summary>
    /// <param name="id">插件唯一 Id。</param>
    /// <returns>插件状态；插件不存在时返回 null。</returns>
    public PluginStatus? GetPluginStatus(string id)
    {
        return GetRegistration(id)?.Status;
    }

    /// <summary>
    /// 获取指定插件最近一次启动或停止失败的信息。
    /// </summary>
    /// <param name="id">插件唯一 Id。</param>
    /// <returns>失败详情；插件不存在或没有错误时返回 null。</returns>
    public string? GetPluginError(string id)
    {
        return GetRegistration(id)?.LastError;
    }

    /// <summary>
    /// 获取全部插件状态的只读快照。
    /// </summary>
    /// <returns>以插件 Id 为键的只读状态字典。</returns>
    public IReadOnlyDictionary<string, PluginStatus> GetAllPluginStatuses()
    {
        lock (_syncRoot)
        {
            var statuses = _plugins.ToDictionary(
                item => item.Key,
                item => item.Value.Status,
                StringComparer.OrdinalIgnoreCase);
            return new ReadOnlyDictionary<string, PluginStatus>(statuses);
        }
    }

    /// <summary>
    /// 判断插件 Id 是否已注册。
    /// </summary>
    /// <param name="id">插件唯一 Id。</param>
    /// <returns>已注册时返回 <see langword="true"/>。</returns>
    public bool IsPluginIdRegistered(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        lock (_syncRoot)
        {
            return _plugins.ContainsKey(id);
        }
    }

    /// <summary>
    /// 判断插件实例是否已按引用注册。
    /// </summary>
    /// <param name="plugin">需要检查的插件实例。</param>
    /// <returns>同一实例已注册时返回 <see langword="true"/>。</returns>
    public bool IsPluginInstanceRegistered(IPlugin plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);

        lock (_syncRoot)
        {
            return _plugins.Values.Any(
                registration => ReferenceEquals(registration.Plugin, plugin));
        }
    }

    /// <summary>
    /// 原子注册单个插件。
    /// </summary>
    /// <param name="request">插件注册请求。</param>
    /// <returns>注册结果；重复 Id 或实例不会写入注册表。</returns>
    public PluginRegistrationResult Register(PluginRegistrationRequest request)
    {
        PluginRegistrationResult result;

        lock (_syncRoot)
        {
            var nextPlugins = new Dictionary<string, PluginRegistration>(
                _plugins,
                StringComparer.OrdinalIgnoreCase);
            result = TryAddRegistration(
                nextPlugins,
                request,
                checkInstanceBeforeId: true);

            if (result.Registration is not null)
            {
                _plugins = nextPlugins;
            }
        }

        return result;
    }

    /// <summary>
    /// 在单个锁内检查并原子提交一批插件注册。
    /// </summary>
    /// <param name="requests">需要注册的插件请求。</param>
    /// <returns>
    /// 与输入顺序对应的注册结果；可注册项统一提交，
    /// 重复项被拒绝且不会破坏已有注册。
    /// </returns>
    public IReadOnlyList<PluginRegistrationResult> RegisterBatch(
        IReadOnlyList<PluginRegistrationRequest> requests)
    {
        ArgumentNullException.ThrowIfNull(requests);

        if (requests.Count == 0)
        {
            return [];
        }

        var results = new PluginRegistrationResult[requests.Count];
        var hasRegistrationsToCommit = false;

        lock (_syncRoot)
        {
            var nextPlugins = new Dictionary<string, PluginRegistration>(
                _plugins,
                StringComparer.OrdinalIgnoreCase);

            for (var index = 0; index < requests.Count; index++)
            {
                results[index] = TryAddRegistration(
                    nextPlugins,
                    requests[index],
                    checkInstanceBeforeId: false);
                hasRegistrationsToCommit |= results[index].Registration is not null;
            }

            if (hasRegistrationsToCommit)
            {
                _plugins = nextPlugins;
            }
        }

        return results;
    }

    /// <summary>
    /// 仅从活动注册表中移除仍处于已加载状态的插件。
    /// </summary>
    /// <param name="id">插件唯一 Id。</param>
    /// <param name="registration">找到的注册信息；未找到时为 null。</param>
    /// <returns>插件处于 <see cref="PluginStatus.Loaded"/> 并成功移除时返回 true。</returns>
    public bool TryDeactivateLoadedPlugin(
        string id,
        out PluginRegistration? registration)
    {
        registration = null;
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        lock (_syncRoot)
        {
            if (!_plugins.TryGetValue(id, out registration))
            {
                registration = null;
                return false;
            }

            if (registration.Status != PluginStatus.Loaded)
            {
                return false;
            }

            _plugins.Remove(id);
            return true;
        }
    }

    /// <summary>
    /// 仅当指定插件仍是当前注册项时将其移除。
    /// </summary>
    /// <param name="id">插件唯一 Id。</param>
    /// <param name="expectedRegistration">调用方此前定位到的注册信息。</param>
    /// <returns>成功移除时返回 <see langword="true"/>。</returns>
    public bool TryRemove(
        string id,
        PluginRegistration expectedRegistration)
    {
        ArgumentNullException.ThrowIfNull(expectedRegistration);

        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        lock (_syncRoot)
        {
            if (!_plugins.TryGetValue(id, out var currentRegistration)
                || !ReferenceEquals(currentRegistration, expectedRegistration))
            {
                return false;
            }

            _plugins.Remove(id);
            return true;
        }
    }

    private static PluginRegistrationResult TryAddRegistration(
        Dictionary<string, PluginRegistration> plugins,
        PluginRegistrationRequest request,
        bool checkInstanceBeforeId)
    {
        if (string.IsNullOrWhiteSpace(request.Id))
        {
            return new PluginRegistrationResult(
                request,
                Registration: null,
                PluginRegistrationFailure.InvalidId);
        }

        if (checkInstanceBeforeId
            && HasPluginInstance(plugins, request.Plugin))
        {
            return new PluginRegistrationResult(
                request,
                Registration: null,
                PluginRegistrationFailure.DuplicatePluginInstance);
        }

        if (plugins.ContainsKey(request.Id))
        {
            return new PluginRegistrationResult(
                request,
                Registration: null,
                PluginRegistrationFailure.DuplicateId);
        }

        if (!checkInstanceBeforeId
            && HasPluginInstance(plugins, request.Plugin))
        {
            return new PluginRegistrationResult(
                request,
                Registration: null,
                PluginRegistrationFailure.DuplicatePluginInstance);
        }

        var registration = new PluginRegistration(
            request.Id,
            request.Name,
            request.Plugin);
        plugins.Add(request.Id, registration);

        return new PluginRegistrationResult(
            request,
            registration,
            PluginRegistrationFailure.None);
    }

    private static bool HasPluginInstance(
        Dictionary<string, PluginRegistration> plugins,
        IPlugin plugin)
    {
        return plugins.Values.Any(
            registration => ReferenceEquals(registration.Plugin, plugin));
    }
}

/// <summary>
/// 插件注册失败原因。
/// </summary>
internal enum PluginRegistrationFailure
{
    None,
    InvalidId,
    DuplicateId,
    DuplicatePluginInstance
}

/// <summary>
/// 单个插件的注册请求。
/// </summary>
internal readonly record struct PluginRegistrationRequest(
    string Id,
    string Name,
    IPlugin Plugin);

/// <summary>
/// 单个插件的注册结果。
/// </summary>
internal readonly record struct PluginRegistrationResult(
    PluginRegistrationRequest Request,
    PluginRegistration? Registration,
    PluginRegistrationFailure Failure);

/// <summary>
/// 保存单个插件的注册信息、运行状态和生命周期串行门控。
/// </summary>
internal sealed class PluginRegistration
{
    private int _status = (int)PluginStatus.Loaded;
    private string? _lastError;
    private CancellationTokenSource? _runCancellation;

    /// <summary>
    /// 创建插件注册信息，初始状态为 <see cref="PluginStatus.Loaded"/>。
    /// </summary>
    /// <param name="id">插件唯一 Id。</param>
    /// <param name="name">插件名称。</param>
    /// <param name="plugin">插件实例。</param>
    public PluginRegistration(string id, string name, IPlugin plugin)
    {
        Id = id;
        Name = name;
        Plugin = plugin;
    }

    /// <summary>插件唯一 Id。</summary>
    public string Id { get; }

    /// <summary>插件名称。</summary>
    public string Name { get; }

    /// <summary>已加载的插件实例。</summary>
    public IPlugin Plugin { get; }

    /// <summary>
    /// 串行化同一插件的启动和停止，避免产生重复后台任务。
    /// </summary>
    public SemaphoreSlim LifecycleGate { get; } = new(1, 1);

    /// <summary>以原子方式读取当前插件状态。</summary>
    public PluginStatus Status => (PluginStatus)Volatile.Read(ref _status);

    /// <summary>最近一次启动或停止失败的详细信息。</summary>
    public string? LastError => Volatile.Read(ref _lastError);

    /// <summary>以原子方式更新当前插件状态，并返回更新前的状态。</summary>
    /// <param name="status">新的插件状态。</param>
    /// <returns>更新前的插件状态。</returns>
    public PluginStatus UpdateStatus(PluginStatus status)
    {
        return (PluginStatus)Interlocked.Exchange(ref _status, (int)status);
    }

    /// <summary>
    /// 当前是否保留了尚未释放的插件运行令牌源。
    /// </summary>
    public bool HasRunCancellation =>
        Volatile.Read(ref _runCancellation) is not null;

    /// <summary>
    /// 为本次插件运行创建独立取消令牌源，并保留给停止流程取消。
    /// </summary>
    /// <returns>新的插件运行取消令牌源。</returns>
    public CancellationTokenSource BeginRunCancellation()
    {
        var cancellation = new CancellationTokenSource();
        var existing = Interlocked.CompareExchange(
            ref _runCancellation,
            cancellation,
            null);
        if (existing is not null)
        {
            cancellation.Dispose();
            throw new InvalidOperationException(
                $"插件“{Id}”已有未释放的运行令牌源。");
        }

        return cancellation;
    }

    /// <summary>
    /// 取消插件运行令牌，通知插件后台任务退出。
    /// </summary>
    /// <returns>取消回调抛出的异常；没有异常时返回 null。</returns>
    public Exception? CancelRun()
    {
        var cancellation = Volatile.Read(ref _runCancellation);
        if (cancellation is null)
        {
            return null;
        }

        try
        {
            cancellation.Cancel();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    /// <summary>
    /// 释放已确认不再被插件使用的运行取消令牌源。
    /// </summary>
    public void DisposeRunCancellation()
    {
        var cancellation = Interlocked.Exchange(ref _runCancellation, null);
        cancellation?.Dispose();
    }

    /// <summary>
    /// 清除之前的错误信息。
    /// </summary>
    public void ClearError()
    {
        Volatile.Write(ref _lastError, null);
    }

    /// <summary>
    /// 保存最近一次启停失败信息。
    /// </summary>
    /// <param name="exception">导致失败异常。</param>
    public void SetError(Exception exception)
    {
        Volatile.Write(ref _lastError, exception.ToString());
    }
}

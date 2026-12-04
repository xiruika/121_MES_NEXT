using System.IO;
using System.Reflection;
using System.Threading;
using Mes121.Contracts;
using Mes121.Contracts.Logging;

namespace Mes121.App.Services;

/// <summary>
/// 管理插件的发现、加载、注册、重新添加、活动移除、查询和异步启停。
/// </summary>
/// <remarks>
/// 每个插件使用独立的非 Collectible <see cref="PluginLoadContext"/>。
/// 单个 DLL 或插件失败只记录日志，不会中断其他插件的加载或停止。
/// 插件状态与并发控制由本类统一管理，调用方不需要在界面代码中保存状态。
/// </remarks>
public sealed class PluginManager
{
    private const string PluginsDirectoryName = "Plugins";

    private static readonly string ContractsAssemblyName =
        typeof(IPlugin).Assembly.GetName().Name
        ?? throw new InvalidOperationException("无法获取 Contracts 程序集名称。");

    // 保护插件注册表和状态快照的并发访问。
    private readonly object _syncRoot = new();
    private readonly ILogService _logService;
    private readonly string _pluginsDirectory;

    // Id 不区分大小写，避免仅大小写不同的重复插件被同时注册。
    private readonly Dictionary<string, PluginRegistration> _plugins =
        new(StringComparer.OrdinalIgnoreCase);

    // 保留非 Collectible 上下文引用；当前版本不支持插件热卸载。
    private readonly List<PluginLoadContext> _loadContexts = [];

    /// <summary>
    /// 创建插件管理器。
    /// </summary>
    /// <param name="logService">用于记录插件加载过程。</param>
    /// <param name="pluginsDirectory">可选的插件目录；默认是程序目录下的 Plugins。</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="logService"/> 为 <see langword="null"/>。
    /// </exception>
    public PluginManager(ILogService logService, string? pluginsDirectory = null)
    {
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));

        var requestedDirectory = string.IsNullOrWhiteSpace(pluginsDirectory)
            ? Path.Combine(AppContext.BaseDirectory, PluginsDirectoryName)
            : pluginsDirectory;

        _pluginsDirectory = Path.GetFullPath(requestedDirectory);
    }

    /// <summary>
    /// 发现并加载插件目录中的 DLL；单个插件失败不会影响其他插件。
    /// </summary>
    /// <remarks>
    /// 递归扫描目录中的所有 DLL。每个候选程序集使用独立加载上下文，
    /// 成功创建的插件初始状态为 <see cref="PluginStatus.Loaded"/>。
    /// </remarks>
    public void LoadPlugins()
    {
        _logService.Info($"开始发现插件，目录：{_pluginsDirectory}");

        if (!Directory.Exists(_pluginsDirectory))
        {
            _logService.Info($"插件目录不存在，跳过加载：{_pluginsDirectory}");
            return;
        }

        string[] pluginFiles;
        try
        {
            pluginFiles = Directory
                .EnumerateFiles(_pluginsDirectory, "*.dll", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception exception)
        {
            _logService.Error($"枚举插件目录“{_pluginsDirectory}”失败。", exception);
            return;
        }

        if (pluginFiles.Length == 0)
        {
            _logService.Info("插件目录中没有找到 DLL。");
            return;
        }

        var loadedCount = 0;
        var failedFileCount = 0;

        foreach (var pluginPath in pluginFiles)
        {
            try
            {
                var assemblyName = AssemblyName.GetAssemblyName(pluginPath);
                if (string.Equals(
                    assemblyName.Name,
                    ContractsAssemblyName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    _logService.Info($"跳过 Contracts 程序集副本：{pluginPath}");
                    continue;
                }

                _logService.Info($"正在加载插件程序集：{pluginPath}");

                var loadContext = new PluginLoadContext(pluginPath);
                _loadContexts.Add(loadContext);

                var assembly = loadContext.LoadFromAssemblyPath(pluginPath);
                var count = LoadPluginsFromAssembly(pluginPath, assembly);

                if (count == 0)
                {
                    _logService.Info($"程序集未包含可加载的 IPlugin：{pluginPath}");
                }

                loadedCount += count;
            }
            catch (Exception exception)
            {
                failedFileCount++;
                _logService.Error($"加载插件程序集失败，已跳过：{pluginPath}", exception);
            }
        }

        _logService.Info(
            $"插件加载完成：成功 {loadedCount} 个，失败文件 {failedFileCount} 个。");
    }

    /// <summary>
    /// 获取当前已注册的全部插件快照。
    /// </summary>
    /// <returns>插件实例快照；后续注册不会修改已返回的集合。</returns>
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
    /// 重新注册一个空闲插件实例，并将状态初始化为 <see cref="PluginStatus.Loaded"/>。
    /// </summary>
    /// <param name="plugin">需要重新添加的插件实例。</param>
    /// <returns>注册成功时返回 <see langword="true"/>；Id 无效或已存在时返回 <see langword="false"/>。</returns>
    /// <remarks>
    /// 插件程序集使用非 Collectible 加载上下文，因此这里重新添加的是已经加载的实例，
    /// 不会再次加载 DLL，也不会自动调用 <see cref="IPlugin.StartAsync"/>。
    /// </remarks>
    public bool AddPlugin(IPlugin plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        return RegisterPlugin(plugin);
    }

    /// <summary>
    /// 从活动中移除一个尚未启动的插件，不调用插件的停止方法。
    /// </summary>
    /// <param name="id">需要停用的插件 Id。</param>
    /// <returns>插件处于 <see cref="PluginStatus.Loaded"/> 并成功移除时为 <see langword="true"/>。</returns>
    /// <remarks>
    /// 此方法用于恢复上次启动时隐藏的插件界面。运行中的插件必须使用
    /// <see cref="RemovePluginAsync"/>，以确保后台任务先安全停止。
    /// </remarks>
    public bool DeactivateLoadedPlugin(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            _logService.Error("无法停用插件：Id 不能为空。");
            return false;
        }

        PluginRegistration? registration;
        lock (_syncRoot)
        {
            if (!_plugins.TryGetValue(id, out registration))
            {
                return false;
            }

            if (registration.Status != PluginStatus.Loaded)
            {
                _logService.Error($"无法停用未处于 Loaded 状态的插件：{id}");
                return false;
            }

            _plugins.Remove(id);
        }

        _logService.Info($"插件已从活动中停用：{registration.Name}（{id}）");
        return true;
    }

    /// <summary>
    /// 根据唯一 Id 查询插件；不存在时返回 null。
    /// </summary>
    /// <param name="id">插件的唯一 Id。</param>
    /// <returns>匹配的插件；Id 无效或不存在时返回 <see langword="null"/>。</returns>
    public IPlugin? GetPluginById(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        lock (_syncRoot)
        {
            return _plugins.TryGetValue(id, out var registration)
                ? registration.Plugin
                : null;
        }
    }

    /// <summary>
    /// 获取指定插件的当前状态；插件不存在时返回 null。
    /// </summary>
    /// <param name="id">插件的唯一 Id。</param>
    /// <returns>插件当前状态；Id 无效或不存在时返回 <see langword="null"/>。</returns>
    public PluginStatus? GetPluginStatus(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        lock (_syncRoot)
        {
            return _plugins.TryGetValue(id, out var registration)
                ? registration.Status
                : null;
        }
    }

    /// <summary>
    /// 获取全部插件状态的快照。
    /// </summary>
    /// <returns>以插件 Id 为键的状态字典；后续状态变化不会修改该快照。</returns>
    public IReadOnlyDictionary<string, PluginStatus> GetAllPluginStatuses()
    {
        lock (_syncRoot)
        {
            return _plugins.ToDictionary(
                item => item.Key,
                item => item.Value.Status,
                StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// 获取指定插件最近一次启动或停止失败的详细信息。
    /// </summary>
    /// <param name="id">插件的唯一 Id。</param>
    /// <returns>失败详情；插件不存在、没有失败或成功后已清除时返回 null。</returns>
    public string? GetPluginError(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        lock (_syncRoot)
        {
            return _plugins.TryGetValue(id, out var registration)
                ? registration.LastError
                : null;
        }
    }

    /// <summary>
    /// 根据 Id 异步启动插件；重复启动不会再次执行插件启动方法。
    /// </summary>
    /// <param name="id">需要启动的插件 Id。</param>
    /// <param name="cancellationToken">传递给插件启动方法的取消令牌。</param>
    /// <returns>插件已运行或本次启动成功时为 <see langword="true"/>。</returns>
    /// <remarks>
    /// 每个插件的启动和停止通过独立异步门控串行执行。
    /// 状态按 Loaded/Stopped/Faulted、Starting、Running 转换；
    /// 启动异常会记录日志并转为 <see cref="PluginStatus.Faulted"/>。
    /// </remarks>
    public async Task<bool> StartPluginAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        var registration = FindPluginRegistration(id, "启动");
        if (registration is null)
        {
            return false;
        }

        try
        {
            await registration.LifecycleGate
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException exception)
        {
            _logService.Error($"启动插件“{id}”已取消。", exception);
            return false;
        }

        try
        {
            var currentStatus = registration.Status;
            if (currentStatus is PluginStatus.Running or PluginStatus.Starting)
            {
                _logService.Info($"插件已在运行或启动中，忽略重复启动：{id}");
                return true;
            }

            var startupCancellation = registration.BeginStartup(cancellationToken);
            registration.ClearError();
            registration.SetStatus(PluginStatus.Starting);
            _logService.Info($"正在启动插件：{id}");

            try
            {
                await registration.Plugin
                    .StartAsync(startupCancellation.Token)
                    .ConfigureAwait(false);

                registration.SetStatus(PluginStatus.Running);
                _logService.Info($"插件启动成功：{id}");
                return true;
            }
            catch (Exception exception)
            {
                registration.CancelBackgroundTasks();
                registration.DisposeStartupCancellation();
                registration.SetError(exception);
                registration.SetStatus(PluginStatus.Faulted);
                _logService.Error($"插件启动失败：{id}", exception);
                return false;
            }
        }
        finally
        {
            registration.LifecycleGate.Release();
        }
    }

    /// <summary>
    /// 根据 Id 异步停止插件；重复停止是安全的。
    /// </summary>
    /// <param name="id">需要停止的插件 Id。</param>
    /// <returns>插件已停止或本次停止成功时为 <see langword="true"/>。</returns>
    /// <remarks>
    /// 调用方会等待插件 <see cref="IPlugin.StopAsync"/> 完成，
    /// 因此插件应确保该方法返回前其后台任务已经退出。
    /// </remarks>
    public async Task<bool> StopPluginAsync(string id)
    {
        var registration = FindPluginRegistration(id, "停止");
        return registration is not null
            && await StopPluginAsync(registration).ConfigureAwait(false);
    }

    /// <summary>
    /// 停止并从活动中移除指定插件，保留左侧插件菜单所需的插件实例。
    /// </summary>
    /// <param name="id">需要移除的插件 Id。</param>
    /// <returns>插件已停止并从活动中移除时为 <see langword="true"/>。</returns>
    /// <remarks>
    /// 插件停止失败时不会移除注册，避免仍运行的后台功能失去停止入口。
    /// 随后可以调用 <see cref="AddPlugin"/> 将同一插件重新注册为 <see cref="PluginStatus.Loaded"/>。
    /// </remarks>
    public async Task<bool> RemovePluginAsync(string id)
    {
        var registration = FindPluginRegistration(id, "移除");
        if (registration is null)
        {
            return false;
        }

        if (!await StopPluginAsync(registration).ConfigureAwait(false))
        {
            return false;
        }

        lock (_syncRoot)
        {
            if (!_plugins.TryGetValue(id, out var currentRegistration)
                || !ReferenceEquals(currentRegistration, registration))
            {
                _logService.Error($"移除插件“{id}”失败：插件注册已发生变化。");
                return false;
            }

            _plugins.Remove(id);
        }

        _logService.Info($"插件已从活动中移除：{registration.Name}（{id}）");
        return true;
    }

    /// <summary>
    /// 异步停止全部已注册插件；单个插件失败不会中断其余插件。
    /// </summary>
    /// <remarks>
    /// 按插件 Id 排序后逐个停止，确保上一个插件的后台任务退出后再处理下一个插件。
    /// 停止异常由本方法记录，不会向调用方传播。
    /// </remarks>
    public async Task StopAllPluginsAsync()
    {
        PluginRegistration[] registrations;
        lock (_syncRoot)
        {
            registrations = _plugins.Values
                .OrderBy(registration => registration.Id, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        foreach (var registration in registrations)
        {
            try
            {
                await StopPluginAsync(registration).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                _logService.Error(
                    $"停止插件“{registration.Id}”时发生未处理异常，已继续停止其他插件。",
                    exception);
            }
        }
    }

    /// <summary>
    /// 对已定位插件执行串行停止和状态更新。
    /// </summary>
    /// <param name="registration">需要停止的插件注册信息。</param>
    /// <returns>插件已停止或本次停止成功时为 <see langword="true"/>。</returns>
    private async Task<bool> StopPluginAsync(PluginRegistration registration)
    {
        await registration.LifecycleGate.WaitAsync().ConfigureAwait(false);

        try
        {
            var currentStatus = registration.Status;
            if (currentStatus is PluginStatus.Stopped or PluginStatus.Stopping)
            {
                _logService.Info($"插件已停止或正在停止，忽略重复停止：{registration.Id}");
                return true;
            }

            if (currentStatus == PluginStatus.Loaded)
            {
                registration.ClearError();
                registration.SetStatus(PluginStatus.Stopped);
                _logService.Info($"插件尚未启动，已标记为停止：{registration.Id}");
                return true;
            }

            registration.SetStatus(PluginStatus.Stopping);
            _logService.Info($"正在停止插件：{registration.Id}");

            try
            {
                // 先取消启动时传入的令牌，再等待插件自行结束并清理后台任务。
                registration.CancelBackgroundTasks();

                // StopAsync 应等待插件内部后台任务完成后再返回。
                await registration.Plugin.StopAsync().ConfigureAwait(false);
                registration.DisposeStartupCancellation();
                registration.ClearError();
                registration.SetStatus(PluginStatus.Stopped);
                _logService.Info($"插件停止成功：{registration.Id}");
                return true;
            }
            catch (Exception exception)
            {
                registration.DisposeStartupCancellation();
                registration.SetError(exception);
                registration.SetStatus(PluginStatus.Faulted);
                _logService.Error($"插件停止失败：{registration.Id}", exception);
                return false;
            }
        }
        finally
        {
            registration.LifecycleGate.Release();
        }
    }

    /// <summary>
    /// 查找插件注册信息；Id 无效或插件不存在时记录错误并返回 null。
    /// </summary>
    /// <param name="id">需要查找的插件 Id。</param>
    /// <param name="action">用于日志描述的操作名称，例如“启动”或“停止”。</param>
    /// <returns>匹配的注册信息；未找到时返回 <see langword="null"/>。</returns>
    private PluginRegistration? FindPluginRegistration(string id, string action)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            _logService.Error($"无法{action}插件：Id 不能为空。");
            return null;
        }

        lock (_syncRoot)
        {
            if (_plugins.TryGetValue(id, out var registration))
            {
                return registration;
            }
        }

        _logService.Error($"无法{action}插件：未找到 Id“{id}”。");
        return null;
    }

    /// <summary>
    /// 加载程序集中所有可实例化的插件类型。
    /// </summary>
    /// <param name="assemblyPath">程序集路径，用于日志和部分类型加载异常记录。</param>
    /// <param name="assembly">已经加载到插件上下文中的程序集。</param>
    /// <returns>成功注册的插件数量。</returns>
    private int LoadPluginsFromAssembly(string assemblyPath, Assembly assembly)
    {
        var loadedCount = 0;

        foreach (var type in GetLoadableTypes(assemblyPath, assembly))
        {
            if (!IsPluginType(type))
            {
                continue;
            }

            try
            {
                if (Activator.CreateInstance(type) is not IPlugin plugin)
                {
                    _logService.Error($"无法创建插件实例：{type.FullName}");
                    continue;
                }

                if (RegisterPlugin(plugin))
                {
                    loadedCount++;
                }
            }
            catch (Exception exception)
            {
                _logService.Error($"创建插件“{type.FullName}”失败，已跳过。", exception);
            }
        }

        return loadedCount;
    }

    /// <summary>
    /// 获取程序集中可加载的类型；部分类型失败时继续处理其余类型。
    /// </summary>
    /// <param name="assemblyPath">程序集路径，用于日志记录。</param>
    /// <param name="assembly">需要读取类型的程序集。</param>
    /// <returns>成功读取到的类型集合。</returns>
    private IEnumerable<Type> GetLoadableTypes(string assemblyPath, Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            var loaderExceptions = exception.LoaderExceptions
                .OfType<Exception>()
                .ToArray();

            if (loaderExceptions.Length > 0)
            {
                _logService.Error(
                    $"读取程序集“{assemblyPath}”中的部分类型失败，将继续加载可用类型。",
                    new AggregateException(loaderExceptions));
            }

            return exception.Types.OfType<Type>();
        }
    }

    /// <summary>
    /// 校验插件 Id 并注册插件实例。
    /// </summary>
    /// <param name="plugin">需要注册的插件实例。</param>
    /// <returns>注册成功时返回 <see langword="true"/>；Id 无效或重复时返回 <see langword="false"/>。</returns>
    private bool RegisterPlugin(IPlugin plugin)
    {
        var id = plugin.Id;
        if (string.IsNullOrWhiteSpace(id))
        {
            _logService.Error($"插件“{plugin.GetType().FullName}”的 Id 为空，已跳过。");
            return false;
        }

        var name = plugin.Name;
        var registration = new PluginRegistration(id, name, plugin);

        lock (_syncRoot)
        {
            if (_plugins.ContainsKey(id))
            {
                _logService.Error($"插件 Id 重复，已跳过：{id}");
                return false;
            }

            _plugins.Add(id, registration);
        }

        _logService.Info($"已注册插件：{name}（{id}）");
        return true;
    }

    /// <summary>
    /// 判断类型是否为可实例化的具体插件类型。
    /// </summary>
    /// <param name="type">需要检查的类型。</param>
    /// <returns>类型可直接实例化为插件时返回 <see langword="true"/>。</returns>
    private static bool IsPluginType(Type type)
    {
        return type.IsClass
            && !type.IsAbstract
            && !type.ContainsGenericParameters
            && typeof(IPlugin).IsAssignableFrom(type);
    }

    /// <summary>
    /// 保存单个插件的注册信息、运行状态和生命周期串行门控。
    /// </summary>
    private sealed class PluginRegistration
    {
        private int _status = (int)PluginStatus.Loaded;
        private string? _lastError;
        private CancellationTokenSource? _startupCancellation;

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

        /// <summary>以原子方式更新当前插件状态。</summary>
        /// <param name="status">新的插件状态。</param>
        public void SetStatus(PluginStatus status)
        {
            Volatile.Write(ref _status, (int)status);
        }

        /// <summary>
        /// 创建本次插件启动使用的取消令牌源，并保留给停止流程取消。
        /// </summary>
        /// <param name="cancellationToken">调用方提供的取消令牌。</param>
        /// <returns>与调用方令牌关联的启动取消令牌源。</returns>
        public CancellationTokenSource BeginStartup(CancellationToken cancellationToken)
        {
            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Volatile.Write(ref _startupCancellation, cancellation);
            return cancellation;
        }

        /// <summary>
        /// 取消插件启动令牌，通知插件后台任务退出。
        /// </summary>
        public void CancelBackgroundTasks()
        {
            Volatile.Read(ref _startupCancellation)?.Cancel();
        }

        /// <summary>
        /// 释放已完成的启动取消令牌源。
        /// </summary>
        public void DisposeStartupCancellation()
        {
            var cancellation = Interlocked.Exchange(ref _startupCancellation, null);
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
}

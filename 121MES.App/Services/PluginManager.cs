using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using Mes121.Contracts;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;

namespace Mes121.App.Services;

/// <summary>
/// 管理插件的发现、加载、注册、重新添加、活动移除、查询和异步启停。
/// </summary>
/// <remarks>
/// 每个插件使用独立的非 Collectible <see cref="PluginLoadContext"/>。
/// 单个插件包或插件实例失败只记录日志，不会中断其他插件的加载或停止。
/// 插件状态与并发控制由本类统一管理，调用方不需要在界面代码中保存状态。
/// </remarks>
public sealed class PluginManager
{
    private const string PluginsDirectoryName = "Plugins";
    private const string PluginManifestFileName = "plugin.json";
    private const string AutoStartConfigKeyPrefix = "Plugins.AutoStart.";

    private static readonly string ContractsAssemblyName =
        typeof(IPlugin).Assembly.GetName().Name
        ?? throw new InvalidOperationException("无法获取 Contracts 程序集名称。");
    private static readonly JsonSerializerOptions PluginManifestJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    // 保护插件注册表和状态快照的并发访问。
    private readonly object _syncRoot = new();
    private readonly object _loadSyncRoot = new();
    private readonly ILogService _logService;
    private readonly IPluginContext? _pluginContext;
    private readonly IConfigService? _configService;
    private readonly string _pluginsDirectory;

    // Id 不区分大小写，避免仅大小写不同的重复插件被同时注册。
    private Dictionary<string, PluginRegistration> _plugins =
        new(StringComparer.OrdinalIgnoreCase);

    // 保留非 Collectible 上下文引用；当前版本不支持插件热卸载。
    private readonly List<PluginLoadContext> _loadContexts = [];
    private readonly HashSet<string> _attemptedPluginDirectories =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _claimedEntryAssemblyNames =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 当插件运行状态发生实际变化时发生。
    /// </summary>
    public event EventHandler<PluginStatusChangedEventArgs>? PluginStatusChanged;

    /// <summary>
    /// 创建插件管理器。
    /// </summary>
    /// <param name="logService">用于记录插件加载过程。</param>
    /// <param name="pluginsDirectory">可选的插件目录；默认是程序目录下的 Plugins。</param>
    /// <param name="pluginContext">可选的插件公共上下文。</param>
    /// <param name="configService">可选的配置服务，用于覆盖插件的 AutoStart 默认值。</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="logService"/> 为 <see langword="null"/>。
    /// </exception>
    public PluginManager(
        ILogService logService,
        string? pluginsDirectory = null,
        IPluginContext? pluginContext = null,
        IConfigService? configService = null)
    {
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
        _pluginContext = pluginContext;
        _configService = configService;

        var requestedDirectory = string.IsNullOrWhiteSpace(pluginsDirectory)
            ? Path.Combine(AppContext.BaseDirectory, PluginsDirectoryName)
            : pluginsDirectory;

        _pluginsDirectory = Path.GetFullPath(requestedDirectory);
    }

    /// <summary>
    /// 发现并加载插件根目录中的插件包；单个插件失败不会影响其他插件。
    /// </summary>
    /// <remarks>
    /// 每个直属子目录代表一个插件包，入口 DLL 由 plugin.json 指定；
    /// 缺少清单时仅接受与唯一 deps.json 同名的 DLL。依赖 DLL 只参与解析。
    /// </remarks>
    public void LoadPlugins()
    {
        lock (_loadSyncRoot)
        {
            LoadPluginsCore();
        }
    }

    private void LoadPluginsCore()
    {
        _logService.Info($"开始发现插件，目录：{_pluginsDirectory}");

        if (!Directory.Exists(_pluginsDirectory))
        {
            _logService.Info($"插件目录不存在，跳过加载：{_pluginsDirectory}");
            return;
        }

        string[] pluginDirectories;
        try
        {
            pluginDirectories = Directory
                .EnumerateDirectories(_pluginsDirectory, "*", SearchOption.TopDirectoryOnly)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var looseDlls = Directory
                .EnumerateFiles(_pluginsDirectory, "*.dll", SearchOption.TopDirectoryOnly)
                .ToArray();
            if (looseDlls.Length > 0)
            {
                _logService.Error(
                    $"插件根目录中不允许直接放置 DLL，已忽略：{string.Join(", ", looseDlls)}");
            }
        }
        catch (Exception exception)
        {
            _logService.Error($"枚举插件目录“{_pluginsDirectory}”失败。", exception);
            return;
        }

        if (pluginDirectories.Length == 0)
        {
            _logService.Info("插件目录中没有找到插件包目录。");
            return;
        }

        var loadedCount = 0;
        var successfulPackageCount = 0;
        var failedPackageCount = 0;

        foreach (var pluginDirectory in pluginDirectories)
        {
            var pluginName = Path.GetFileName(
                pluginDirectory.TrimEnd(
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar));
            string? entryAssemblyPath = null;
            var phase = "检查插件目录";

            try
            {
                var directoryIdentity = Path.GetFullPath(pluginDirectory);
                if (!_attemptedPluginDirectories.Add(directoryIdentity))
                {
                    throw new InvalidOperationException(
                        $"重复插件目录，已拒绝再次加载：{pluginDirectory}");
                }

                phase = "发现入口程序集";
                entryAssemblyPath = ResolvePluginEntryAssembly(pluginDirectory);

                phase = "检查入口程序集重复";
                var assemblyName = AssemblyName.GetAssemblyName(entryAssemblyPath);
                if (string.Equals(
                    assemblyName.Name,
                    ContractsAssemblyName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        $"插件入口不能是 Contracts 程序集副本：{entryAssemblyPath}");
                }

                if (string.IsNullOrWhiteSpace(assemblyName.Name))
                {
                    throw new InvalidOperationException(
                        $"无法读取插件入口程序集名称：{entryAssemblyPath}");
                }

                if (!_claimedEntryAssemblyNames.Add(assemblyName.Name))
                {
                    throw new InvalidOperationException(
                        $"插件入口程序集重复，已拒绝加载：{assemblyName.FullName}；"
                        + $"入口 DLL：{entryAssemblyPath}");
                }

                phase = "创建加载上下文";
                var loadContext = new PluginLoadContext(pluginName, entryAssemblyPath);

                phase = "加载入口程序集";
                _logService.Info($"正在加载插件入口程序集：{entryAssemblyPath}");
                var assembly = loadContext.LoadFromAssemblyPath(entryAssemblyPath);
                _loadContexts.Add(loadContext);

                phase = "验证 Contracts 程序集身份";
                loadContext.ValidateContractsReferences(assembly);

                phase = "读取插件类型";
                var pluginTypes = GetLoadableTypes(entryAssemblyPath, assembly);
                if (pluginTypes.Length == 0)
                {
                    throw new InvalidOperationException(
                        $"插件入口程序集不包含可加载类型：{entryAssemblyPath}");
                }

                phase = "创建插件实例";
                var candidates = CreatePluginCandidates(entryAssemblyPath, pluginTypes);

                phase = "注册插件";
                var count = RegisterPluginCandidates(candidates);
                if (count == 0 && candidates.Count == 0)
                {
                    throw new InvalidOperationException(
                        $"插件入口程序集未包含可注册的 IPlugin：{entryAssemblyPath}");
                }

                loadedCount += count;
                successfulPackageCount++;
            }
            catch (Exception exception)
            {
                failedPackageCount++;
                LogPluginLoadFailure(
                    pluginName,
                    pluginDirectory,
                    entryAssemblyPath,
                    phase,
                    exception);
            }
        }

        _logService.Info(
            $"插件加载完成：成功插件 {loadedCount} 个，"
            + $"成功插件包 {successfulPackageCount} 个，失败插件包 {failedPackageCount} 个。");
    }

    /// <summary>
    /// 按插件默认设置和可选配置启动所有 AutoStart 插件。
    /// </summary>
    /// <param name="cancellationToken">控制自动启动批次的取消令牌。</param>
    /// <remarks>
    /// 插件按 Id 排序后逐个启动，单个插件失败不会中断其他插件。
    /// 配置键为 <c>Plugins.AutoStart.&lt;插件Id&gt;</c>，值只接受 true 或 false；
    /// 配置缺失或无效时使用 <see cref="IPlugin.AutoStart"/> 的默认值。
    /// </remarks>
    public async Task StartAutoStartPluginsAsync(
        CancellationToken cancellationToken = default)
    {
        PluginRegistration[] registrations;
        lock (_syncRoot)
        {
            registrations = _plugins.Values
                .OrderBy(registration => registration.Id, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        _logService.Info($"开始检查插件自动启动，已注册插件 {registrations.Length} 个。");

        var candidateCount = 0;
        var successCount = 0;
        var failureCount = 0;
        var wasCanceled = false;

        foreach (var registration in registrations)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                wasCanceled = true;
                _logService.Info("插件自动启动已取消，剩余插件不再启动。");
                break;
            }

            bool shouldAutoStart;
            try
            {
                shouldAutoStart = ResolveAutoStart(registration);
            }
            catch (Exception exception)
            {
                failureCount++;
                registration.SetError(exception);
                UpdatePluginStatus(registration, PluginStatus.Faulted);
                _logService.Error(
                    $"读取插件“{registration.Id}”的 AutoStart 设置失败，"
                    + "已跳过自动启动。",
                    exception);
                continue;
            }

            if (!shouldAutoStart)
            {
                continue;
            }

            candidateCount++;
            _logService.Info(
                $"插件符合自动启动条件：{registration.Name}（{registration.Id}）");

            try
            {
                var started = await StartPluginAsync(
                        registration.Id,
                        cancellationToken)
                    .ConfigureAwait(false);

                if (started)
                {
                    successCount++;
                    continue;
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    wasCanceled = true;
                    _logService.Info("插件自动启动已取消，剩余插件不再启动。");
                    break;
                }

                failureCount++;
                _logService.Error(
                    $"插件自动启动失败：{registration.Name}（{registration.Id}）");
            }
            catch (Exception exception)
            {
                failureCount++;
                registration.SetError(exception);
                UpdatePluginStatus(registration, PluginStatus.Faulted);
                _logService.Error(
                    $"插件自动启动时发生未处理异常："
                    + $"{registration.Name}（{registration.Id}）",
                    exception);
            }
        }

        var cancellationText = wasCanceled ? "，批次已取消" : string.Empty;
        _logService.Info(
            $"插件自动启动完成：候选 {candidateCount} 个，"
            + $"成功 {successCount} 个，失败 {failureCount} 个{cancellationText}。");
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

    private bool ResolveAutoStart(PluginRegistration registration)
    {
        var defaultValue = registration.Plugin.AutoStart;
        if (_configService is null)
        {
            return defaultValue;
        }

        var configKey = AutoStartConfigKeyPrefix + registration.Id;
        var configuredValue = _configService.GetString(configKey, string.Empty);
        if (string.IsNullOrWhiteSpace(configuredValue))
        {
            return defaultValue;
        }

        if (bool.TryParse(configuredValue.Trim(), out var configuredAutoStart))
        {
            if (configuredAutoStart != defaultValue)
            {
                _logService.Info(
                    $"插件“{registration.Id}”使用配置覆盖 AutoStart 默认值："
                    + $"{defaultValue} -> {configuredAutoStart}");
            }

            return configuredAutoStart;
        }

        _logService.Error(
            $"插件“{registration.Id}”的 AutoStart 配置值无效："
            + $"“{configuredValue}”；键：{configKey}。将使用默认值 {defaultValue}。");
        return defaultValue;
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
    /// <param name="cancellationToken">
    /// 控制本次启动操作及等待过程的取消令牌；不会作为插件长期运行令牌。
    /// </param>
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

            if (cancellationToken.IsCancellationRequested)
            {
                _logService.Info($"启动插件“{id}”已取消，未创建运行令牌。");
                return false;
            }

            // Faulted 可能来自上一次停止失败。必须先清理遗留运行资源，
            // 不能直接覆盖 CancellationTokenSource 后开始新的运行。
            if (registration.HasRunCancellation)
            {
                _logService.Info($"插件“{id}”的遗留运行资源尚未清理，正在先执行停止。");
                if (!await StopPluginLockedAsync(registration).ConfigureAwait(false))
                {
                    _logService.Error(
                        $"插件“{id}”无法开始新的运行：上一次运行资源清理失败。");
                    return false;
                }
            }

            if (cancellationToken.IsCancellationRequested)
            {
                _logService.Info($"启动插件“{id}”已取消，未创建运行令牌。");
                return false;
            }

            CancellationTokenSource runCancellation;
            try
            {
                runCancellation = registration.BeginRunCancellation();
            }
            catch (Exception exception)
            {
                registration.SetError(exception);
                UpdatePluginStatus(registration, PluginStatus.Faulted);
                _logService.Error($"创建插件“{id}”运行令牌失败。", exception);
                return false;
            }

            registration.ClearError();
            UpdatePluginStatus(registration, PluginStatus.Starting);
            _logService.Info($"正在启动插件：{id}");

            Task startTask;
            try
            {
                startTask = registration.Plugin.StartAsync(runCancellation.Token);
            }
            catch (Exception exception)
            {
                await HandleFailedStartAsync(
                        registration,
                        startTask: null,
                        exception,
                        startupWasCanceled: false)
                    .ConfigureAwait(false);
                return false;
            }

            try
            {
                await startTask.WaitAsync(cancellationToken).ConfigureAwait(false);

                // 插件可能恰好在调用方取消的同时完成。只有调用方令牌仍未取消时，
                // 才把本次启动视为成功并保留运行令牌。
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException exception)
                when (cancellationToken.IsCancellationRequested)
            {
                _logService.Info($"启动插件“{id}”的启动操作已取消，正在清理运行资源。");
                await HandleFailedStartAsync(
                        registration,
                        startTask,
                        exception,
                        startupWasCanceled: true)
                    .ConfigureAwait(false);
                return false;
            }
            catch (Exception exception)
            {
                await HandleFailedStartAsync(
                        registration,
                        startTask,
                        exception,
                        startupWasCanceled: false)
                    .ConfigureAwait(false);
                return false;
            }

            UpdatePluginStatus(registration, PluginStatus.Running);
            _logService.Info($"插件启动成功：{id}");
            return true;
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
            return await StopPluginLockedAsync(registration).ConfigureAwait(false);
        }
        finally
        {
            registration.LifecycleGate.Release();
        }
    }

    /// <summary>
    /// 在已持有插件生命周期锁时执行停止。
    /// </summary>
    private async Task<bool> StopPluginLockedAsync(PluginRegistration registration)
    {
        var currentStatus = registration.Status;
        if (currentStatus == PluginStatus.Stopped
            && !registration.HasRunCancellation)
        {
            _logService.Info($"插件已停止，忽略重复停止：{registration.Id}");
            return true;
        }

        if (currentStatus == PluginStatus.Loaded
            && !registration.HasRunCancellation)
        {
            registration.ClearError();
            UpdatePluginStatus(registration, PluginStatus.Stopped);
            _logService.Info($"插件尚未启动，已标记为停止：{registration.Id}");
            return true;
        }

        UpdatePluginStatus(registration, PluginStatus.Stopping);
        _logService.Info($"正在停止插件：{registration.Id}");

        // 先取消插件运行令牌，再等待 StopAsync 确认其后台任务已经退出。
        var cancellationException = registration.CancelRun();
        var stopException = await TryStopPluginAsync(registration).ConfigureAwait(false);

        if (cancellationException is null && stopException is null)
        {
            // 只有 StopAsync 成功后，才允许释放仍可能被插件引用的运行令牌源。
            registration.DisposeRunCancellation();
            registration.ClearError();
            UpdatePluginStatus(registration, PluginStatus.Stopped);
            _logService.Info($"插件停止成功：{registration.Id}");
            return true;
        }

        var failure = CombineExceptions(
            "插件停止未完成。",
            cancellationException,
            stopException);
        registration.SetError(failure);
        UpdatePluginStatus(registration, PluginStatus.Faulted);
        _logService.Error($"插件停止失败：{registration.Id}", failure);
        return false;
    }

    /// <summary>
    /// 启动失败或启动操作取消后，取消运行令牌并调用 StopAsync 清理可能已创建的资源。
    /// </summary>
    private async Task HandleFailedStartAsync(
        PluginRegistration registration,
        Task? startTask,
        Exception operationException,
        bool startupWasCanceled)
    {
        // 必须先取消运行令牌，使已经创建的后台任务开始退出，再等待启动任务完成。
        var cancellationException = registration.CancelRun();
        Exception? startException = operationException;

        if (startTask is not null)
        {
            try
            {
                await startTask.ConfigureAwait(false);
                startException = null;
            }
            catch (Exception exception)
            {
                startException = exception;
            }
        }

        var stopException = await TryStopPluginAsync(registration).ConfigureAwait(false);

        if (cancellationException is null && stopException is null)
        {
            // 插件已确认停止，本次运行令牌源可以安全释放。
            registration.DisposeRunCancellation();

            if (startupWasCanceled)
            {
                registration.ClearError();
                UpdatePluginStatus(registration, PluginStatus.Stopped);
                _logService.Info($"插件“{registration.Id}”的启动操作已取消并完成清理。");
                return;
            }

            var startFailure = startException ?? operationException;
            registration.SetError(startFailure);
            UpdatePluginStatus(registration, PluginStatus.Faulted);
            _logService.Error($"插件启动失败：{registration.Id}", startFailure);
            return;
        }

        var failure = CombineExceptions(
            "插件启动失败后的运行资源清理未完成。",
            startupWasCanceled ? null : startException,
            cancellationException,
            stopException);
        registration.SetError(failure);
        UpdatePluginStatus(registration, PluginStatus.Faulted);
        _logService.Error($"插件启动失败且清理未完成：{registration.Id}", failure);
    }

    private async Task<Exception?> TryStopPluginAsync(PluginRegistration registration)
    {
        try
        {
            await registration.Plugin.StopAsync().ConfigureAwait(false);
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private static Exception CombineExceptions(
        string message,
        params Exception?[] exceptions)
    {
        var failures = exceptions
            .OfType<Exception>()
            .ToArray();

        return failures.Length == 1
            ? failures[0]
            : new AggregateException(message, failures);
    }

    /// <summary>
    /// 通过统一入口更新插件状态，并仅在状态实际变化时通知订阅方。
    /// </summary>
    /// <param name="registration">状态所属的插件注册信息。</param>
    /// <param name="newStatus">新的插件状态。</param>
    private void UpdatePluginStatus(
        PluginRegistration registration,
        PluginStatus newStatus)
    {
        var oldStatus = registration.UpdateStatus(newStatus);
        if (oldStatus == newStatus)
        {
            return;
        }

        var handlers = PluginStatusChanged;
        if (handlers is null)
        {
            return;
        }

        var eventArgs = new PluginStatusChangedEventArgs(
            registration.Id,
            registration.Name,
            oldStatus,
            newStatus,
            registration.LastError);

        // 单个订阅方失败不应破坏插件生命周期，也不应阻止其他订阅方收到通知。
        foreach (var callback in handlers.GetInvocationList())
        {
            try
            {
                ((EventHandler<PluginStatusChangedEventArgs>)callback)(this, eventArgs);
            }
            catch (Exception exception)
            {
                _logService.Error(
                    $"处理插件“{registration.Id}”状态变化通知时失败。",
                    exception);
            }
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
    /// 解析插件包的唯一入口 DLL。
    /// </summary>
    /// <remarks>
    /// 优先读取 plugin.json。兼容旧部署时，只接受与唯一 deps.json 同名的 DLL；
    /// 其他 DLL 一律只作为依赖，不参与入口扫描。
    /// </remarks>
    private static string ResolvePluginEntryAssembly(string pluginDirectory)
    {
        var manifestPath = Path.Combine(pluginDirectory, PluginManifestFileName);
        if (File.Exists(manifestPath))
        {
            PluginManifest? manifest;
            using (var stream = File.OpenRead(manifestPath))
            {
                manifest = JsonSerializer.Deserialize<PluginManifest>(
                    stream,
                    PluginManifestJsonOptions);
            }

            var entryAssembly = manifest?.EntryAssembly;
            if (string.IsNullOrWhiteSpace(entryAssembly)
                || !string.Equals(
                    Path.GetFileName(entryAssembly),
                    entryAssembly,
                    StringComparison.Ordinal)
                || Path.IsPathRooted(entryAssembly)
                || !string.Equals(
                    Path.GetExtension(entryAssembly),
                    ".dll",
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"插件清单中的 entryAssembly 必须是插件目录顶层的 DLL 文件名：{manifestPath}");
            }

            var manifestEntryPath = Path.GetFullPath(
                Path.Combine(pluginDirectory, entryAssembly));
            if (!File.Exists(manifestEntryPath))
            {
                throw new FileNotFoundException(
                    $"插件清单指定的入口 DLL 不存在：{manifestEntryPath}",
                    manifestEntryPath);
            }

            return manifestEntryPath;
        }

        var topLevelDlls = Directory
            .EnumerateFiles(pluginDirectory, "*.dll", SearchOption.TopDirectoryOnly)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var depsCandidates = topLevelDlls
            .Where(path => File.Exists(
                Path.ChangeExtension(path, ".deps.json")))
            .ToArray();

        if (depsCandidates.Length == 1)
        {
            return depsCandidates[0];
        }

        if (depsCandidates.Length > 1)
        {
            throw new InvalidOperationException(
                $"插件目录存在多个入口候选，请通过 {PluginManifestFileName} 明确入口 DLL："
                + $"{pluginDirectory}；候选：{string.Join(", ", depsCandidates)}");
        }

        if (topLevelDlls.Length == 1)
        {
            return topLevelDlls[0];
        }

        throw new InvalidOperationException(
            $"无法确定插件入口 DLL。插件目录必须包含 {PluginManifestFileName}，"
            + $"或唯一的“DLL + 同名 deps.json”：{pluginDirectory}");
    }

    /// <summary>
    /// 创建并初始化入口程序集中的插件候选，完成校验后再统一提交注册。
    /// </summary>
    private IReadOnlyList<PluginCandidate> CreatePluginCandidates(
        string assemblyPath,
        IReadOnlyList<Type> pluginTypes)
    {
        var candidates = new List<PluginCandidate>();
        var candidateIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var candidateInstances = new HashSet<IPlugin>(ReferenceEqualityComparer.Instance);
        var foundPluginType = false;

        foreach (var type in pluginTypes)
        {
            if (!IsPluginType(type))
            {
                continue;
            }

            foundPluginType = true;

            try
            {
                if (Activator.CreateInstance(type) is not IPlugin plugin)
                {
                    _logService.Error($"无法创建插件实例：{type.FullName}");
                    continue;
                }

                var id = plugin.Id;
                if (string.IsNullOrWhiteSpace(id))
                {
                    _logService.Error(
                        $"插件“{type.FullName}”的 Id 为空，已拒绝加载：{assemblyPath}");
                    continue;
                }

                var name = plugin.Name;
                if (candidateIds.Contains(id))
                {
                    _logService.Error(
                        $"同一插件入口中存在重复插件 Id，已拒绝：{id}；"
                        + $"入口 DLL：{assemblyPath}");
                    continue;
                }

                if (candidateInstances.Contains(plugin))
                {
                    _logService.Error(
                        $"同一插件入口中存在重复插件实例，已拒绝：{id}；"
                        + $"入口 DLL：{assemblyPath}");
                    continue;
                }

                if (IsPluginIdRegistered(id))
                {
                    _logService.Error(
                        $"插件 Id 已注册，已拒绝重复加载：{id}；"
                        + $"入口 DLL：{assemblyPath}");
                    continue;
                }

                if (IsPluginInstanceRegistered(plugin))
                {
                    _logService.Error(
                        $"插件实例已注册，已拒绝重复加载：{id}；"
                        + $"入口 DLL：{assemblyPath}");
                    continue;
                }

                if (_pluginContext is not null)
                {
                    plugin.Initialize(_pluginContext);
                }

                candidateIds.Add(id);
                candidateInstances.Add(plugin);
                candidates.Add(new PluginCandidate(type, id, name, plugin));
            }
            catch (Exception exception)
            {
                _logService.Error(
                    $"创建或初始化插件“{type.FullName}”失败，已跳过；"
                    + $"入口 DLL：{assemblyPath}",
                    exception);
            }
        }

        if (!foundPluginType)
        {
            throw new InvalidOperationException(
                $"插件入口程序集未包含 IPlugin 实现类型：{assemblyPath}");
        }

        return candidates;
    }

    /// <summary>
    /// 原子提交一个入口程序集的全部插件候选。
    /// </summary>
    private int RegisterPluginCandidates(IReadOnlyList<PluginCandidate> candidates)
    {
        if (candidates.Count == 0)
        {
            return 0;
        }

        var addedCandidates = new List<PluginCandidate>();

        lock (_syncRoot)
        {
            var nextPlugins = new Dictionary<string, PluginRegistration>(
                _plugins,
                StringComparer.OrdinalIgnoreCase);

            foreach (var candidate in candidates)
            {
                if (nextPlugins.ContainsKey(candidate.Id))
                {
                    _logService.Error(
                        $"插件 Id 在注册阶段重复，已拒绝：{candidate.Id}");
                    continue;
                }

                if (nextPlugins.Values.Any(
                    registration => ReferenceEquals(
                        registration.Plugin,
                        candidate.Plugin)))
                {
                    _logService.Error(
                        $"插件实例在注册阶段重复，已拒绝：{candidate.Id}");
                    continue;
                }

                nextPlugins.Add(
                    candidate.Id,
                    new PluginRegistration(
                        candidate.Id,
                        candidate.Name,
                        candidate.Plugin));
                addedCandidates.Add(candidate);
            }

            if (addedCandidates.Count > 0)
            {
                _plugins = nextPlugins;
            }
        }

        foreach (var candidate in addedCandidates)
        {
            _logService.Info(
                $"已注册插件：{candidate.Name}（{candidate.Id}）；"
                + $"类型：{candidate.Type.FullName}");
        }

        return addedCandidates.Count;
    }

    /// <summary>
    /// 获取程序集中全部类型；任何类型加载失败都视为整个入口程序集加载失败。
    /// </summary>
    private static Type[] GetLoadableTypes(string assemblyPath, Assembly assembly)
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

            throw new InvalidOperationException(
                $"读取插件入口程序集类型失败：{assemblyPath}",
                loaderExceptions.Length > 0
                    ? new AggregateException(loaderExceptions)
                    : exception);
        }
    }

    /// <summary>
    /// 校验插件 Id 并注册单个插件实例。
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

        lock (_syncRoot)
        {
            if (_plugins.Values.Any(
                registration => ReferenceEquals(registration.Plugin, plugin)))
            {
                _logService.Error($"插件实例重复，已拒绝注册：{id}");
                return false;
            }

            if (_plugins.ContainsKey(id))
            {
                _logService.Error($"插件 Id 重复，已跳过：{id}");
                return false;
            }

            var nextPlugins = new Dictionary<string, PluginRegistration>(
                _plugins,
                StringComparer.OrdinalIgnoreCase);
            nextPlugins.Add(id, new PluginRegistration(id, name, plugin));
            _plugins = nextPlugins;
        }

        _logService.Info($"已注册插件：{name}（{id}）");
        return true;
    }

    private bool IsPluginIdRegistered(string id)
    {
        lock (_syncRoot)
        {
            return _plugins.ContainsKey(id);
        }
    }

    private bool IsPluginInstanceRegistered(IPlugin plugin)
    {
        lock (_syncRoot)
        {
            return _plugins.Values.Any(
                registration => ReferenceEquals(registration.Plugin, plugin));
        }
    }

    /// <summary>
    /// 记录包含插件、入口 DLL、阶段和缺失依赖的加载失败信息。
    /// </summary>
    private void LogPluginLoadFailure(
        string pluginName,
        string pluginDirectory,
        string? entryAssemblyPath,
        string phase,
        Exception exception)
    {
        var missingAssemblyName = FindMissingAssemblyName(exception);
        var message =
            $"插件加载失败。插件：{pluginName}；目录：{pluginDirectory}；"
            + $"入口 DLL：{entryAssemblyPath ?? "<未解析>"}；阶段：{phase}";

        if (!string.IsNullOrWhiteSpace(missingAssemblyName))
        {
            message += $"；缺少程序集：{missingAssemblyName}";
        }

        _logService.Error($"{message}。", exception);
    }

    private static string? FindMissingAssemblyName(Exception exception)
    {
        if (exception is PluginDependencyLoadException dependencyException)
        {
            return dependencyException.DependencyName;
        }

        if (exception is ReflectionTypeLoadException typeLoadException)
        {
            foreach (var loaderException in typeLoadException.LoaderExceptions
                .OfType<Exception>())
            {
                var missingAssemblyName = FindMissingAssemblyName(loaderException);
                if (missingAssemblyName is not null)
                {
                    return missingAssemblyName;
                }
            }
        }

        if (exception is AggregateException aggregateException)
        {
            foreach (var innerException in aggregateException.InnerExceptions)
            {
                var missingAssemblyName = FindMissingAssemblyName(innerException);
                if (missingAssemblyName is not null)
                {
                    return missingAssemblyName;
                }
            }
        }

        if (exception is FileNotFoundException fileNotFoundException)
        {
            return NormalizeAssemblyName(fileNotFoundException.FileName);
        }

        if (exception is FileLoadException fileLoadException)
        {
            return NormalizeAssemblyName(fileLoadException.FileName);
        }

        return exception.InnerException is null
            ? null
            : FindMissingAssemblyName(exception.InnerException);
    }

    private static string? NormalizeAssemblyName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var assemblyName = fileName
            .Split(',', 2)[0]
            .Trim();
        var simpleName = Path.GetFileName(assemblyName);
        if (string.Equals(
            Path.GetExtension(simpleName),
            ".dll",
            StringComparison.OrdinalIgnoreCase))
        {
            simpleName = Path.GetFileNameWithoutExtension(simpleName);
        }

        return string.IsNullOrWhiteSpace(simpleName)
            ? assemblyName
            : simpleName;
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
    /// 插件包清单；只用于指定本包唯一的入口 DLL。
    /// </summary>
    private sealed class PluginManifest
    {
        public string? EntryAssembly { get; set; }
    }

    /// <summary>
    /// 已创建并初始化、等待批量提交注册的插件候选。
    /// </summary>
    private sealed record PluginCandidate(
        Type Type,
        string Id,
        string Name,
        IPlugin Plugin);

    /// <summary>
    /// 保存单个插件的注册信息、运行状态和生命周期串行门控。
    /// </summary>
    private sealed class PluginRegistration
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
}

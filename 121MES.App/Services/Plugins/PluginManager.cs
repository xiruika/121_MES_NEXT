using System.IO;
using System.Reflection;
using Mes121.App.Services;
using Mes121.Contracts;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;

namespace Mes121.App.Services.Plugins;

/// <summary>
/// 协调插件发现、程序集加载、注册和生命周期管理。
/// </summary>
internal sealed class PluginManager : IPluginService
{
    private readonly object _loadSyncRoot = new();
    private readonly ILogService _logService;
    private readonly PluginRegistry _registry = new();
    private readonly PluginDiscoveryService _discoveryService;
    private readonly PluginAssemblyLoader _assemblyLoader;
    private readonly PluginLifecycleService _lifecycleService;

    public PluginManager(
        ILogService logService,
        string? pluginsDirectory = null,
        IPluginContext? pluginContext = null,
        IConfigService? configService = null)
    {
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
        _discoveryService = new PluginDiscoveryService(
            _logService,
            pluginsDirectory);
        _assemblyLoader = new PluginAssemblyLoader(
            _logService,
            pluginContext);
        _lifecycleService = new PluginLifecycleService(
            _registry,
            _logService,
            configService);
    }

    /// <inheritdoc />
    public event EventHandler<PluginStatusChangedEventArgs>? PluginStatusChanged
    {
        add => _lifecycleService.PluginStatusChanged += value;
        remove => _lifecycleService.PluginStatusChanged -= value;
    }

    /// <summary>
    /// 发现、加载并注册插件目录中的插件。
    /// </summary>
    public void LoadPlugins()
    {
        lock (_loadSyncRoot)
        {
            LoadPluginsCore();
        }
    }

    /// <inheritdoc />
    public Task StartAutoStartPluginsAsync(
        CancellationToken cancellationToken = default)
    {
        return _lifecycleService.StartAutoStartPluginsAsync(cancellationToken);
    }

    /// <inheritdoc />
    public IReadOnlyList<IPlugin> GetAllPlugins()
    {
        return _registry.GetAllPlugins();
    }

    /// <inheritdoc />
    public bool AddPlugin(IPlugin plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        return RegisterPlugin(plugin);
    }

    /// <inheritdoc />
    public bool DeactivateLoadedPlugin(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            _logService.Error("无法停用插件：Id 不能为空。");
            return false;
        }

        var deactivated = _registry.TryDeactivateLoadedPlugin(
            id,
            out var registration);
        if (!deactivated)
        {
            if (registration is not null)
            {
                _logService.Error($"无法停用未处于 Loaded 状态的插件：{id}");
            }

            return false;
        }

        _logService.Info(
            $"插件已从活动中停用：{registration!.Name}（{id}）");
        return true;
    }

    /// <inheritdoc />
    public IPlugin? GetPluginById(string id)
    {
        return _registry.GetPluginById(id);
    }

    /// <inheritdoc />
    public PluginStatus? GetPluginStatus(string id)
    {
        return _registry.GetPluginStatus(id);
    }

    /// <summary>
    /// 获取全部插件状态的只读快照。
    /// </summary>
    public IReadOnlyDictionary<string, PluginStatus> GetAllPluginStatuses()
    {
        return _registry.GetAllPluginStatuses();
    }

    /// <inheritdoc />
    public string? GetPluginError(string id)
    {
        return _registry.GetPluginError(id);
    }

    /// <inheritdoc />
    public Task<bool> StartPluginAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        return _lifecycleService.StartPluginAsync(id, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> StopPluginAsync(string id)
    {
        return _lifecycleService.StopPluginAsync(id);
    }

    /// <inheritdoc />
    public Task<bool> RemovePluginAsync(string id)
    {
        return _lifecycleService.RemovePluginAsync(id);
    }

    /// <summary>
    /// 异步停止全部已注册插件。
    /// </summary>
    public Task StopAllPluginsAsync()
    {
        return _lifecycleService.StopAllPluginsAsync();
    }

    private void LoadPluginsCore()
    {
        var discovery = _discoveryService.DiscoverPackages();
        var loadedCount = 0;
        var successfulPackageCount = 0;
        var failedPackageCount = discovery.FailedPackageCount;

        foreach (var package in discovery.Packages)
        {
            try
            {
                var candidates = _assemblyLoader.LoadCandidates(
                    package,
                    _registry);
                var count = RegisterPluginCandidates(candidates);
                if (count == 0 && candidates.Count == 0)
                {
                    throw new InvalidOperationException(
                        $"插件入口程序集未包含可注册的 IPlugin：{package.EntryAssemblyPath}");
                }

                loadedCount += count;
                successfulPackageCount++;
            }
            catch (PluginPackageLoadException exception)
            {
                failedPackageCount++;
                LogPackageLoadFailure(
                    exception.Package,
                    exception.Phase,
                    exception);
            }
            catch (Exception exception)
            {
                failedPackageCount++;
                LogPackageLoadFailure(
                    package,
                    "注册插件",
                    exception);
            }
        }

        _logService.Info(
            $"插件加载完成：成功插件 {loadedCount} 个，"
            + $"成功插件包 {successfulPackageCount} 个，"
            + $"失败插件包 {failedPackageCount} 个。");
    }

    private int RegisterPluginCandidates(
        IReadOnlyList<PluginCandidate> candidates)
    {
        if (candidates.Count == 0)
        {
            return 0;
        }

        var requests = candidates
            .Select(candidate => new PluginRegistrationRequest(
                candidate.Id,
                candidate.Name,
                candidate.Plugin))
            .ToArray();
        var results = _registry.RegisterBatch(requests);
        var addedCount = 0;

        for (var index = 0; index < candidates.Count; index++)
        {
            var candidate = candidates[index];
            switch (results[index].Failure)
            {
                case PluginRegistrationFailure.DuplicateId:
                    _logService.Error(
                        $"插件 Id 在注册阶段重复，已拒绝：{candidate.Id}");
                    continue;
                case PluginRegistrationFailure.DuplicatePluginInstance:
                    _logService.Error(
                        $"插件实例在注册阶段重复，已拒绝：{candidate.Id}");
                    continue;
                case PluginRegistrationFailure.InvalidId:
                    _logService.Error(
                        $"插件 Id 在注册阶段无效，已拒绝：{candidate.Id}");
                    continue;
            }

            addedCount++;
            _logService.Info(
                $"已注册插件：{candidate.Name}（{candidate.Id}）；"
                + $"类型：{candidate.Type.FullName}");
        }

        return addedCount;
    }

    private bool RegisterPlugin(IPlugin plugin)
    {
        var id = plugin.Id;
        if (string.IsNullOrWhiteSpace(id))
        {
            _logService.Error(
                $"插件“{plugin.GetType().FullName}”的 Id 为空，已跳过。");
            return false;
        }

        var name = plugin.Name;
        var result = _registry.Register(
            new PluginRegistrationRequest(id, name, plugin));

        switch (result.Failure)
        {
            case PluginRegistrationFailure.DuplicatePluginInstance:
                _logService.Error($"插件实例重复，已拒绝注册：{id}");
                return false;
            case PluginRegistrationFailure.DuplicateId:
                _logService.Error($"插件 Id 重复，已跳过：{id}");
                return false;
            case PluginRegistrationFailure.InvalidId:
                _logService.Error(
                    $"插件“{plugin.GetType().FullName}”的 Id 无效，已跳过。");
                return false;
        }

        _logService.Info($"已注册插件：{name}（{id}）");
        return true;
    }

    private void LogPackageLoadFailure(
        PluginPackage package,
        string phase,
        Exception exception)
    {
        var missingAssemblyName = FindMissingAssemblyName(exception);
        var message =
            $"插件加载失败。插件：{package.Name}；目录：{package.Directory}；"
            + $"入口 DLL：{package.EntryAssemblyPath}；阶段：{phase}";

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
                var missingAssemblyName =
                    FindMissingAssemblyName(loaderException);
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
                var missingAssemblyName =
                    FindMissingAssemblyName(innerException);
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
}

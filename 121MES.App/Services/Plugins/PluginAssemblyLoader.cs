using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Mes121.Contracts;
using Mes121.Contracts.Logging;

namespace Mes121.App.Services.Plugins;

/// <summary>
/// 加载插件入口程序集，并创建、验证可注册的插件候选。
/// </summary>
internal sealed class PluginAssemblyLoader
{
    private static readonly string ContractsAssemblyName =
        typeof(IPlugin).Assembly.GetName().Name
        ?? throw new InvalidOperationException("无法获取 Contracts 程序集名称。");

    private readonly ILogService _logService;
    private readonly IPluginContext? _pluginContext;
    private readonly List<PluginLoadContext> _loadContexts = [];
    private readonly HashSet<string> _claimedEntryAssemblyNames =
        new(StringComparer.OrdinalIgnoreCase);

    public PluginAssemblyLoader(
        ILogService logService,
        IPluginContext? pluginContext = null)
    {
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
        _pluginContext = pluginContext;
    }

    /// <summary>
    /// 加载一个插件包的入口程序集并创建候选实例。
    /// </summary>
    public IReadOnlyList<PluginCandidate> LoadCandidates(
        PluginPackage package,
        PluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(registry);

        var phase = "检查入口程序集重复";

        try
        {
            var assemblyName = AssemblyName.GetAssemblyName(
                package.EntryAssemblyPath);
            if (string.Equals(
                assemblyName.Name,
                ContractsAssemblyName,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"插件入口不能是 Contracts 程序集副本：{package.EntryAssemblyPath}");
            }

            if (string.IsNullOrWhiteSpace(assemblyName.Name))
            {
                throw new InvalidOperationException(
                    $"无法读取插件入口程序集名称：{package.EntryAssemblyPath}");
            }

            if (!_claimedEntryAssemblyNames.Add(assemblyName.Name))
            {
                throw new InvalidOperationException(
                    $"插件入口程序集重复，已拒绝加载：{assemblyName.FullName}；"
                    + $"入口 DLL：{package.EntryAssemblyPath}");
            }

            phase = "创建加载上下文";
            var loadContext = new PluginLoadContext(
                package.Name,
                package.EntryAssemblyPath);

            phase = "加载入口程序集";
            _logService.Info($"正在加载插件入口程序集：{package.EntryAssemblyPath}");
            var assembly = loadContext.LoadFromAssemblyPath(
                package.EntryAssemblyPath);
            _loadContexts.Add(loadContext);

            phase = "验证 Contracts 程序集身份";
            loadContext.ValidateContractsReferences(assembly);

            phase = "读取插件类型";
            var pluginTypes = GetLoadableTypes(
                package.EntryAssemblyPath,
                assembly);
            if (pluginTypes.Length == 0)
            {
                throw new InvalidOperationException(
                    $"插件入口程序集不包含可加载类型：{package.EntryAssemblyPath}");
            }

            phase = "创建插件实例";
            return CreatePluginCandidates(
                package.EntryAssemblyPath,
                pluginTypes,
                registry);
        }
        catch (PluginPackageLoadException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new PluginPackageLoadException(
                package,
                phase,
                exception);
        }
    }

    private IReadOnlyList<PluginCandidate> CreatePluginCandidates(
        string assemblyPath,
        IReadOnlyList<Type> pluginTypes,
        PluginRegistry registry)
    {
        var candidates = new List<PluginCandidate>();
        var candidateIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var candidateInstances = new HashSet<IPlugin>(
            ReferenceEqualityComparer.Instance);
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

                if (registry.IsPluginIdRegistered(id))
                {
                    _logService.Error(
                        $"插件 Id 已注册，已拒绝重复加载：{id}；"
                        + $"入口 DLL：{assemblyPath}");
                    continue;
                }

                if (registry.IsPluginInstanceRegistered(plugin))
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

    private static Type[] GetLoadableTypes(
        string assemblyPath,
        Assembly assembly)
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

    private static bool IsPluginType(Type type)
    {
        return type.IsClass
            && !type.IsAbstract
            && !type.ContainsGenericParameters
            && typeof(IPlugin).IsAssignableFrom(type);
    }
}

/// <summary>
/// 已创建并初始化、等待批量提交注册的插件候选。
/// </summary>
internal sealed record PluginCandidate(
    Type Type,
    string Id,
    string Name,
    IPlugin Plugin);

/// <summary>
/// 表示某个插件包在指定阶段加载失败。
/// </summary>
internal sealed class PluginPackageLoadException : Exception
{
    public PluginPackageLoadException(
        PluginPackage package,
        string phase,
        Exception innerException)
        : base(
            $"插件包“{package.Name}”加载失败，阶段：{phase}。",
            innerException)
    {
        Package = package;
        Phase = phase;
    }

    public PluginPackage Package { get; }

    public string Phase { get; }
}

/// <summary>
/// 为单个插件入口程序集提供独立且不可回收的程序集加载上下文。
/// </summary>
internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private static readonly Assembly HostContractsAssembly = typeof(IPlugin).Assembly;
    private static readonly AssemblyName HostContractsAssemblyName =
        HostContractsAssembly.GetName();
    private static readonly HashSet<string> FrameworkAssemblyNames =
        CreateFrameworkAssemblyNames();

    private readonly AssemblyDependencyResolver _resolver;

    public PluginLoadContext(string pluginName, string entryAssemblyPath)
        : base($"Plugin:{pluginName}", isCollectible: false)
    {
        if (string.IsNullOrWhiteSpace(pluginName))
        {
            throw new ArgumentException("插件名称不能为空。", nameof(pluginName));
        }

        EntryAssemblyPath = Path.GetFullPath(entryAssemblyPath);
        PluginDirectory = Path.GetDirectoryName(EntryAssemblyPath)
            ?? throw new ArgumentException(
                "无法确定插件入口 DLL 所在目录。",
                nameof(entryAssemblyPath));
        PluginName = pluginName;
        _resolver = new AssemblyDependencyResolver(EntryAssemblyPath);
    }

    public string PluginName { get; }

    public string PluginDirectory { get; }

    public string EntryAssemblyPath { get; }

    public void ValidateContractsReferences(Assembly assembly)
    {
        foreach (var referencedAssembly in assembly.GetReferencedAssemblies())
        {
            if (!IsContractsAssembly(referencedAssembly.Name))
            {
                continue;
            }

            EnsureContractsIdentityCompatible(referencedAssembly);
        }
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (string.IsNullOrWhiteSpace(assemblyName.Name))
        {
            return null;
        }

        if (IsContractsAssembly(assemblyName.Name))
        {
            EnsureContractsIdentityCompatible(assemblyName);
            return HostContractsAssembly;
        }

        var assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
        if (assemblyPath is not null)
        {
            return LoadManagedDependency(
                assemblyName.Name,
                assemblyPath,
                "解析托管依赖");
        }

        var localAssemblyPath = Path.Combine(
            PluginDirectory,
            $"{assemblyName.Name}.dll");
        if (File.Exists(localAssemblyPath))
        {
            return LoadManagedDependency(
                assemblyName.Name,
                localAssemblyPath,
                "扫描插件目录");
        }

        if (FrameworkAssemblyNames.Contains(assemblyName.Name))
        {
            return null;
        }

        throw new PluginDependencyLoadException(
            assemblyName.Name,
            PluginName,
            PluginDirectory,
            EntryAssemblyPath,
            "解析托管依赖",
            $"插件包内和 deps.json 中均未找到依赖文件：{assemblyName.Name}.dll");
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var libraryPath = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        if (libraryPath is null)
        {
            libraryPath = FindLocalUnmanagedDll(unmanagedDllName);
            if (libraryPath is null)
            {
                return IntPtr.Zero;
            }
        }

        EnsurePathBelongsToPlugin(
            libraryPath,
            unmanagedDllName,
            "解析原生依赖");

        if (!File.Exists(libraryPath))
        {
            throw new PluginDependencyLoadException(
                unmanagedDllName,
                PluginName,
                PluginDirectory,
                EntryAssemblyPath,
                "解析原生依赖",
                $"依赖文件不存在：{libraryPath}");
        }

        return LoadUnmanagedDllFromPath(libraryPath);
    }

    private string? FindLocalUnmanagedDll(string unmanagedDllName)
    {
        if (string.IsNullOrWhiteSpace(unmanagedDllName))
        {
            return null;
        }

        var localPath = Path.Combine(PluginDirectory, unmanagedDllName);
        if (File.Exists(localPath))
        {
            return localPath;
        }

        if (Path.HasExtension(unmanagedDllName))
        {
            return null;
        }

        localPath = Path.Combine(
            PluginDirectory,
            $"{unmanagedDllName}.dll");
        return File.Exists(localPath) ? localPath : null;
    }

    private Assembly LoadManagedDependency(
        string dependencyName,
        string assemblyPath,
        string phase)
    {
        EnsurePathBelongsToPlugin(assemblyPath, dependencyName, phase);

        if (!File.Exists(assemblyPath))
        {
            throw new PluginDependencyLoadException(
                dependencyName,
                PluginName,
                PluginDirectory,
                EntryAssemblyPath,
                phase,
                $"依赖文件不存在：{assemblyPath}");
        }

        return LoadFromAssemblyPath(assemblyPath);
    }

    private void EnsurePathBelongsToPlugin(
        string path,
        string dependencyName,
        string phase)
    {
        var fullPath = Path.GetFullPath(path);
        var relativePath = Path.GetRelativePath(PluginDirectory, fullPath);

        if (relativePath == ".."
            || relativePath.StartsWith(
                $"..{Path.DirectorySeparatorChar}",
                StringComparison.Ordinal)
            || Path.IsPathRooted(relativePath))
        {
            throw new PluginDependencyLoadException(
                dependencyName,
                PluginName,
                PluginDirectory,
                EntryAssemblyPath,
                phase,
                $"依赖路径位于插件目录之外：{fullPath}");
        }
    }

    private void EnsureContractsIdentityCompatible(AssemblyName referencedAssembly)
    {
        var referencedVersion = referencedAssembly.Version ?? new Version(0, 0, 0, 0);
        var hostVersion = HostContractsAssemblyName.Version ?? new Version(0, 0, 0, 0);
        var cultureMatches = string.Equals(
            referencedAssembly.CultureName ?? string.Empty,
            HostContractsAssemblyName.CultureName ?? string.Empty,
            StringComparison.OrdinalIgnoreCase);
        var publicKeyTokenMatches = GetPublicKeyToken(referencedAssembly)
            .SequenceEqual(GetPublicKeyToken(HostContractsAssemblyName));

        if (referencedVersion == hostVersion && cultureMatches && publicKeyTokenMatches)
        {
            return;
        }

        throw new PluginContractsCompatibilityException(
            referencedAssembly,
            HostContractsAssemblyName,
            PluginName,
            PluginDirectory,
            EntryAssemblyPath);
    }

    private static bool IsContractsAssembly(string? assemblyName)
    {
        return string.Equals(
            assemblyName,
            HostContractsAssemblyName.Name,
            StringComparison.OrdinalIgnoreCase);
    }

    private static byte[] GetPublicKeyToken(AssemblyName assemblyName)
    {
        return assemblyName.GetPublicKeyToken() ?? [];
    }

    private static HashSet<string> CreateFrameworkAssemblyNames()
    {
        var runtimeDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            GetDirectoryIdentity(typeof(object).Assembly.Location),
            GetDirectoryIdentity(
                typeof(System.Windows.FrameworkElement).Assembly.Location)
        };
        var frameworkAssemblyNames = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);
        var frameworkPublicKeyTokens = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase)
        {
            "7CEC85D7BEA7798E",
            "CC7B13FFCD2DDD51",
            "31BF3856AD364E35",
            "B03F5F7F11D50A3A",
            "B77A5C561934E089",
            GetTokenIdentity(typeof(object).Assembly.GetName()),
            GetTokenIdentity(
                typeof(System.Windows.FrameworkElement).Assembly.GetName())
        };
        var trustedPlatformAssemblies =
            AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;

        if (string.IsNullOrWhiteSpace(trustedPlatformAssemblies))
        {
            return frameworkAssemblyNames;
        }

        foreach (var assemblyPath in trustedPlatformAssemblies.Split(
            Path.PathSeparator,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var assemblyDirectory = GetDirectoryIdentity(assemblyPath);
                if (!runtimeDirectories.Contains(assemblyDirectory))
                {
                    continue;
                }

                var assemblyName = AssemblyName.GetAssemblyName(assemblyPath);
                if (!string.IsNullOrWhiteSpace(assemblyName.Name)
                    && frameworkPublicKeyTokens.Contains(
                        GetTokenIdentity(assemblyName)))
                {
                    frameworkAssemblyNames.Add(assemblyName.Name);
                }
            }
            catch (Exception exception) when (
                exception is IOException
                    or UnauthorizedAccessException
                    or BadImageFormatException)
            {
                // 单个 TPA 项异常不应阻止插件加载上下文初始化。
            }
        }

        return frameworkAssemblyNames;
    }

    private static string GetDirectoryIdentity(string path)
    {
        return Path.GetDirectoryName(Path.GetFullPath(path))
            ?? throw new ArgumentException(
                "程序集路径必须包含目录。",
                nameof(path));
    }

    private static string GetTokenIdentity(AssemblyName assemblyName)
    {
        return Convert.ToHexString(GetPublicKeyToken(assemblyName));
    }
}

/// <summary>
/// 表示插件依赖无法解析或不在插件包内。
/// </summary>
internal sealed class PluginDependencyLoadException : Exception
{
    public PluginDependencyLoadException(
        string dependencyName,
        string pluginName,
        string pluginDirectory,
        string entryAssemblyPath,
        string phase,
        string details)
        : base(
            $"缺少或无法加载程序集“{dependencyName}”。插件：{pluginName}；"
            + $"目录：{pluginDirectory}；入口 DLL：{entryAssemblyPath}；"
            + $"阶段：{phase}；{details}")
    {
        DependencyName = dependencyName;
        PluginName = pluginName;
        PluginDirectory = pluginDirectory;
        EntryAssemblyPath = entryAssemblyPath;
        Phase = phase;
    }

    public string DependencyName { get; }

    public string PluginName { get; }

    public string PluginDirectory { get; }

    public string EntryAssemblyPath { get; }

    public string Phase { get; }
}

/// <summary>
/// 表示插件引用的 Contracts 与宿主程序集身份不兼容。
/// </summary>
internal sealed class PluginContractsCompatibilityException : Exception
{
    public PluginContractsCompatibilityException(
        AssemblyName referencedAssembly,
        AssemblyName hostAssembly,
        string pluginName,
        string pluginDirectory,
        string entryAssemblyPath)
        : base(
            $"插件引用的 Contracts 程序集与宿主不兼容。插件：{pluginName}；"
            + $"目录：{pluginDirectory}；入口 DLL：{entryAssemblyPath}；"
            + $"插件引用：{referencedAssembly.FullName}；宿主：{hostAssembly.FullName}")
    {
        ReferencedAssembly = referencedAssembly;
        HostAssembly = hostAssembly;
    }

    public AssemblyName ReferencedAssembly { get; }

    public AssemblyName HostAssembly { get; }
}

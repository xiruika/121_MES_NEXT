using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Mes121.Contracts;

namespace Mes121.App.Services;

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

    /// <summary>
    /// 创建插件加载上下文。
    /// </summary>
    /// <param name="pluginName">插件包目录名称。</param>
    /// <param name="entryAssemblyPath">插件入口 DLL 的完整路径。</param>
    public PluginLoadContext(string pluginName, string entryAssemblyPath)
        : base($"Plugin:{pluginName}", isCollectible: false)
    {
        if (string.IsNullOrWhiteSpace(pluginName))
        {
            throw new ArgumentException("插件名称不能为空。", nameof(pluginName));
        }

        EntryAssemblyPath = Path.GetFullPath(entryAssemblyPath);
        PluginDirectory = Path.GetDirectoryName(EntryAssemblyPath)
            ?? throw new ArgumentException("无法确定插件入口 DLL 所在目录。", nameof(entryAssemblyPath));
        PluginName = pluginName;
        _resolver = new AssemblyDependencyResolver(EntryAssemblyPath);
    }

    /// <summary>插件包目录名称。</summary>
    public string PluginName { get; }

    /// <summary>插件包目录的完整路径。</summary>
    public string PluginDirectory { get; }

    /// <summary>插件入口 DLL 的完整路径。</summary>
    public string EntryAssemblyPath { get; }

    /// <summary>
    /// 验证入口程序集声明的 Contracts 引用与宿主兼容。
    /// </summary>
    /// <param name="assembly">已经加载的插件入口程序集。</param>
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

    /// <inheritdoc />
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (string.IsNullOrWhiteSpace(assemblyName.Name))
        {
            return null;
        }

        // Contracts 永远返回宿主已加载的实例，并先验证完整程序集身份。
        if (IsContractsAssembly(assemblyName.Name))
        {
            EnsureContractsIdentityCompatible(assemblyName);
            return HostContractsAssembly;
        }

        var assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
        if (assemblyPath is not null)
        {
            return LoadManagedDependency(assemblyName.Name, assemblyPath, "解析托管依赖");
        }

        // 没有 deps.json 条目时，仍允许从插件包根目录解析显式部署的依赖。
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
            // 仅共享框架程序集允许回落到默认上下文。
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

    /// <inheritdoc />
    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var libraryPath = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        if (libraryPath is null)
        {
            return IntPtr.Zero;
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
        // 与运行时目录过滤组合，避免自包含发布时把应用目录中的私有依赖当成框架。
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
            ?? throw new ArgumentException("程序集路径必须包含目录。", nameof(path));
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

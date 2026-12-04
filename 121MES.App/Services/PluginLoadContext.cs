using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Mes121.Contracts;

namespace Mes121.App.Services;

/// <summary>
/// 为单个插件提供独立且不可回收的程序集加载上下文。
/// </summary>
internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private static readonly string ContractsAssemblyName =
        typeof(IPlugin).Assembly.GetName().Name
        ?? throw new InvalidOperationException("无法获取 Contracts 程序集名称。");

    private readonly AssemblyDependencyResolver _resolver;

    public PluginLoadContext(string pluginAssemblyPath)
        : base(
            $"Plugin:{Path.GetFileNameWithoutExtension(pluginAssemblyPath)}",
            isCollectible: false)
    {
        _resolver = new AssemblyDependencyResolver(pluginAssemblyPath);
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // 插件和主程序必须共享同一个 Contracts 程序集身份。
        if (string.Equals(
            assemblyName.Name,
            ContractsAssemblyName,
            StringComparison.OrdinalIgnoreCase))
        {
            return typeof(IPlugin).Assembly;
        }

        // 插件私有依赖从自身的 deps.json 和输出目录解析，并加载到当前上下文。
        var assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
        if (assemblyPath is not null)
        {
            return LoadFromAssemblyPath(assemblyPath);
        }

        // 未在插件目录找到的框架程序集交由默认上下文解析，避免重复加载 WPF 等平台程序集。
        return null;
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        // 原生依赖同样由插件自己的运行时目标路径解析。
        var libraryPath = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return libraryPath is null
            ? IntPtr.Zero
            : LoadUnmanagedDllFromPath(libraryPath);
    }
}

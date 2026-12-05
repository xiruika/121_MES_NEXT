using System.IO;
using System.Text.Json;
using Mes121.Contracts.Logging;

namespace Mes121.App.Services.Plugins;

/// <summary>
/// 发现插件包并解析每个包的唯一入口程序集。
/// </summary>
internal sealed class PluginDiscoveryService
{
    private const string PluginsDirectoryName = "Plugins";
    private const string PluginManifestFileName = "plugin.json";
    private const string AppProjectFileName = "121MES.App.csproj";
    private const int MaximumAppProjectSearchDepth = 8;

    private static readonly JsonSerializerOptions PluginManifestJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    private readonly ILogService _logService;
    private readonly string _pluginsDirectory;
    private readonly HashSet<string> _attemptedPluginDirectories =
        new(StringComparer.OrdinalIgnoreCase);

    public PluginDiscoveryService(
        ILogService logService,
        string? pluginsDirectory = null)
    {
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));

        var requestedDirectory = string.IsNullOrWhiteSpace(pluginsDirectory)
            ? ResolveDefaultPluginsDirectory(AppContext.BaseDirectory)
            : pluginsDirectory;

        _pluginsDirectory = Path.GetFullPath(requestedDirectory);
    }

    internal static string ResolveDefaultPluginsDirectory(string appBaseDirectory)
    {
        if (string.IsNullOrWhiteSpace(appBaseDirectory))
        {
            throw new ArgumentException(
                "应用基目录不能为空。",
                nameof(appBaseDirectory));
        }

        var normalizedBaseDirectory = Path.GetFullPath(appBaseDirectory);
        var runtimePluginsDirectory = Path.Combine(
            normalizedBaseDirectory,
            PluginsDirectoryName);
        if (Directory.Exists(runtimePluginsDirectory))
        {
            return runtimePluginsDirectory;
        }

        return TryFindAppProjectPluginsDirectory(normalizedBaseDirectory)
            ?? runtimePluginsDirectory;
    }

    private static string? TryFindAppProjectPluginsDirectory(
        string appBaseDirectory)
    {
        DirectoryInfo? directory = new(appBaseDirectory);

        for (var depth = 0;
             directory is not null && depth < MaximumAppProjectSearchDepth;
             depth++)
        {
            if (File.Exists(
                    Path.Combine(directory.FullName, AppProjectFileName)))
            {
                var projectPluginsDirectory = Path.Combine(
                    directory.FullName,
                    PluginsDirectoryName);
                if (Directory.Exists(projectPluginsDirectory))
                {
                    return Path.GetFullPath(projectPluginsDirectory);
                }
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary>
    /// 发现直属插件包目录并解析入口 DLL。
    /// </summary>
    public PluginDiscoveryResult DiscoverPackages()
    {
        _logService.Info($"开始发现插件，目录：{_pluginsDirectory}");

        if (!Directory.Exists(_pluginsDirectory))
        {
            _logService.Info($"插件目录不存在，跳过加载：{_pluginsDirectory}");
            return new PluginDiscoveryResult([], 0);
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
            return new PluginDiscoveryResult([], 0);
        }

        if (pluginDirectories.Length == 0)
        {
            _logService.Info("插件目录中没有找到插件包目录。");
            return new PluginDiscoveryResult([], 0);
        }

        var packages = new List<PluginPackage>();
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
                packages.Add(
                    new PluginPackage(
                        pluginName,
                        pluginDirectory,
                        entryAssemblyPath));
            }
            catch (Exception exception)
            {
                failedPackageCount++;
                LogDiscoveryFailure(
                    pluginName,
                    pluginDirectory,
                    entryAssemblyPath,
                    phase,
                    exception);
            }
        }

        return new PluginDiscoveryResult(packages, failedPackageCount);
    }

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
            .Where(path => File.Exists(Path.ChangeExtension(path, ".deps.json")))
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

    private void LogDiscoveryFailure(
        string pluginName,
        string pluginDirectory,
        string? entryAssemblyPath,
        string phase,
        Exception exception)
    {
        _logService.Error(
            $"插件加载失败。插件：{pluginName}；目录：{pluginDirectory}；"
            + $"入口 DLL：{entryAssemblyPath ?? "<未解析>"}；阶段：{phase}。",
            exception);
    }

    private sealed class PluginManifest
    {
        public string? EntryAssembly { get; set; }
    }
}

/// <summary>
/// 已发现且入口 DLL 存在的插件包。
/// </summary>
internal sealed record PluginPackage(
    string Name,
    string Directory,
    string EntryAssemblyPath);

/// <summary>
/// 插件发现结果。
/// </summary>
internal readonly record struct PluginDiscoveryResult(
    IReadOnlyList<PluginPackage> Packages,
    int FailedPackageCount);

using System.IO;
using System.Text;
using System.Text.Json;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;

namespace Mes121.App.Services;

/// <summary>
/// 将字符串配置保存为程序目录下的 Config/settings.json。
/// 自动创建目录，每次从磁盘读取，不使用全局静态缓存。
/// 配置读写失败仅记录日志，不会导致程序崩溃。
/// </summary>
public sealed class ConfigService : IConfigService
{
    private const string ConfigDirectoryName = "Config";
    private const string ConfigFileName = "settings.json";

    private readonly object _syncRoot = new();
    private readonly ILogService _logService;
    private readonly string _configDirectory;
    private readonly string _configFilePath;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true
    };

    /// <summary>
    /// 初始化配置服务并确保配置目录存在。
    /// </summary>
    /// <param name="logService">用于记录配置读写失败。</param>
    /// <param name="configDirectory">可选的测试目录；默认使用程序目录下的 Config。</param>
    public ConfigService(ILogService logService, string? configDirectory = null)
    {
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));

        var requestedDirectory = string.IsNullOrWhiteSpace(configDirectory)
            ? Path.Combine(AppContext.BaseDirectory, ConfigDirectoryName)
            : configDirectory;

        try
        {
            _configDirectory = Path.GetFullPath(requestedDirectory);
            _configFilePath = Path.Combine(_configDirectory, ConfigFileName);
        }
        catch (Exception exception)
        {
            _configDirectory = string.Empty;
            _configFilePath = string.Empty;
            _logService.Error("初始化配置目录失败。", exception);
            return;
        }

        EnsureConfigDirectory();
    }

    /// <inheritdoc />
    public string GetString(string key, string defaultValue)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            _logService.Error("配置键不能为空。");
            return defaultValue;
        }

        lock (_syncRoot)
        {
            if (!TryLoadConfiguration(out var configuration))
            {
                return defaultValue;
            }

            return configuration.TryGetValue(key, out var value) && value is not null
                ? value
                : defaultValue;
        }
    }

    /// <inheritdoc />
    public bool SaveString(string key, string value)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            _logService.Error("配置键不能为空。");
            return false;
        }

        lock (_syncRoot)
        {
            if (!EnsureConfigDirectory() || !TryLoadConfiguration(out var configuration))
            {
                return false;
            }

            configuration[key] = value;

            try
            {
                var json = JsonSerializer.Serialize(configuration, _jsonOptions);
                SaveAtomically(json);
                return true;
            }
            catch (Exception exception)
            {
                _logService.Error($"保存配置“{key}”失败。", exception);
                return false;
            }
        }
    }

    // 文件不存在时视为空配置；读取或解析失败时记录日志并返回 false。
    private bool TryLoadConfiguration(out Dictionary<string, string?> configuration)
    {
        configuration = new Dictionary<string, string?>(StringComparer.Ordinal);

        if (!EnsureConfigDirectory())
        {
            return false;
        }

        if (!File.Exists(_configFilePath))
        {
            return true;
        }

        try
        {
            var json = File.ReadAllText(_configFilePath, Encoding.UTF8);
            configuration = JsonSerializer.Deserialize<Dictionary<string, string?>>(json, _jsonOptions)
                ?? new Dictionary<string, string?>(StringComparer.Ordinal);
            return true;
        }
        catch (Exception exception)
        {
            _logService.Error($"读取配置文件“{_configFilePath}”失败。", exception);
            return false;
        }
    }

    // 自动创建配置目录，失败时记录日志。
    private bool EnsureConfigDirectory()
    {
        if (_configDirectory.Length == 0)
        {
            return false;
        }

        try
        {
            Directory.CreateDirectory(_configDirectory);
            return true;
        }
        catch (Exception exception)
        {
            _logService.Error($"创建配置目录“{_configDirectory}”失败。", exception);
            return false;
        }
    }

    // 通过临时文件替换，避免保存中断后留下不完整配置。
    private void SaveAtomically(string json)
    {
        var temporaryFilePath = Path.Combine(
            _configDirectory,
            $".{ConfigFileName}.{Guid.NewGuid():N}.tmp");

        try
        {
            File.WriteAllText(
                temporaryFilePath,
                json,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporaryFilePath, _configFilePath, overwrite: true);
        }
        finally
        {
            TryDeleteTemporaryFile(temporaryFilePath);
        }
    }

    private static void TryDeleteTemporaryFile(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
        catch (Exception)
        {
            // 临时文件清理失败不能影响主程序运行。
        }
    }
}

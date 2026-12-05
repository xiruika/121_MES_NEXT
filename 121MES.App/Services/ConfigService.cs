using System.IO;
using System.Text;
using System.Text.Json;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;

namespace Mes121.App.Services;

/// <summary>
/// 将字符串配置保存为程序目录下的 Config/settings.json。
/// 自动创建目录，每次从磁盘读取，不使用全局静态缓存。
/// 配置读写或旧配置导入失败时记录明确错误，不导致应用崩溃。
/// </summary>
public sealed class ConfigService : IConfigService
{
    private const string ConfigDirectoryName = "Config";
    private const string ConfigFileName = "settings.json";
    private const string ConfigBackupFileName = "settings.json.bak";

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

    /// <summary>
    /// 获取实际使用的配置目录；路径无效时为空字符串。
    /// </summary>
    public string ConfigDirectory => _configDirectory;

    /// <summary>
    /// 获取实际使用的配置文件路径；路径无效时为空字符串。
    /// </summary>
    public string ConfigFilePath => _configFilePath;

    /// <inheritdoc />
    public string GetString(string key, string defaultValue)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            _logService.Error("读取配置失败：配置键不能为空或仅包含空白字符。");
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
            _logService.Error("保存配置失败：配置键不能为空或仅包含空白字符。");
            return false;
        }

        if (value is null)
        {
            _logService.Error($"保存配置“{key}”失败：配置值不能为 null。");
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
                _logService.Error(
                    $"保存配置“{key}”到“{_configFilePath}”失败。",
                    exception);
                return false;
            }
        }
    }

    /// <summary>
    /// 只读解析旧 MES 配置，并按显式白名单合并到新 settings.json。
    /// 默认不覆盖新配置中已经存在的键。
    /// </summary>
    /// <param name="legacyConfigDirectory">旧程序 SysConfig 目录。</param>
    /// <param name="overwriteExisting">是否覆盖新配置中已存在的键。</param>
    internal LegacyConfigImportResult ImportLegacyConfiguration(
        string legacyConfigDirectory,
        bool overwriteExisting = false)
    {
        lock (_syncRoot)
        {
            if (_configDirectory.Length == 0)
            {
                var invalidPathResult = new LegacyConfigImportResult();
                AddImportError(
                    invalidPathResult,
                    "导入旧配置失败：新配置目录无效。");
                LogImportErrors(invalidPathResult);
                return invalidPathResult;
            }

            if (string.IsNullOrWhiteSpace(legacyConfigDirectory))
            {
                var missingPathResult = new LegacyConfigImportResult();
                AddImportError(
                    missingPathResult,
                    "导入旧配置失败：旧配置目录不能为空。");
                LogImportErrors(missingPathResult);
                return missingPathResult;
            }

            string resolvedLegacyDirectory;
            try
            {
                resolvedLegacyDirectory = Path.GetFullPath(
                    legacyConfigDirectory);
            }
            catch (Exception exception)
            {
                var invalidLegacyPathResult = new LegacyConfigImportResult();
                AddImportError(
                    invalidLegacyPathResult,
                    $"导入旧配置失败：旧配置目录“{legacyConfigDirectory}”无效。{exception.Message}");
                LogImportErrors(invalidLegacyPathResult);
                return invalidLegacyPathResult;
            }

            if (!EnsureConfigDirectory())
            {
                var directoryResult = new LegacyConfigImportResult();
                AddImportError(
                    directoryResult,
                    $"导入旧配置失败：无法创建新配置目录“{_configDirectory}”。");
                LogImportErrors(directoryResult);
                return directoryResult;
            }

            var result = LegacyConfigImporter.Read(resolvedLegacyDirectory);
            if (!result.Succeeded)
            {
                LogImportErrors(result);
                return result;
            }

            if (!TryLoadConfiguration(out var configuration))
            {
                AddImportError(
                    result,
                    $"导入旧配置失败：现有新配置文件“{_configFilePath}”无法读取或解析，未覆盖原文件。");
                LogImportErrors(result);
                return result;
            }

            var importedCount = 0;
            var skippedExistingCount = 0;
            foreach (var item in result.Values.OrderBy(
                         item => item.Key,
                         StringComparer.Ordinal))
            {
                if (!overwriteExisting && configuration.ContainsKey(item.Key))
                {
                    skippedExistingCount++;
                    continue;
                }

                configuration[item.Key] = item.Value;
                importedCount++;
            }

            if (importedCount > 0)
            {
                try
                {
                    var json = JsonSerializer.Serialize(
                        configuration,
                        _jsonOptions);
                    SaveAtomically(json);
                }
                catch (Exception exception)
                {
                    AddImportError(
                        result,
                        $"导入旧配置后保存“{_configFilePath}”失败：{exception.Message}");
                    LogImportErrors(result);
                    return result;
                }
            }

            result.ImportedCount = importedCount;
            result.SkippedCount += skippedExistingCount;
            result.Succeeded = true;

            _logService.Info(
                $"旧配置导入完成：已写入 {importedCount} 项，"
                + $"跳过 {result.SkippedCount} 项，"
                + $"警告 {result.Warnings.Count} 条。");

            return result;
        }
    }

    // 文件不存在时视为空配置；读取或解析失败时记录明确日志并返回 false。
    private bool TryLoadConfiguration(
        out Dictionary<string, string?> configuration)
    {
        configuration = new Dictionary<string, string?>(
            StringComparer.Ordinal);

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
            var loadedConfiguration =
                JsonSerializer.Deserialize<Dictionary<string, string?>>(
                    json,
                    _jsonOptions);

            if (loadedConfiguration is null)
            {
                _logService.Error(
                    $"读取配置文件“{_configFilePath}”失败：JSON 根对象不能为 null。");
                return false;
            }

            var invalidKey = loadedConfiguration.Keys.FirstOrDefault(
                string.IsNullOrWhiteSpace);
            if (invalidKey is not null)
            {
                _logService.Error(
                    $"读取配置文件“{_configFilePath}”失败：JSON 对象不能包含空配置键。");
                return false;
            }

            configuration = new Dictionary<string, string?>(
                loadedConfiguration,
                StringComparer.Ordinal);
            return true;
        }
        catch (JsonException exception)
        {
            var lineNumber = exception.LineNumber.GetValueOrDefault() + 1;
            var bytePosition =
                exception.BytePositionInLine.GetValueOrDefault() + 1;
            _logService.Error(
                $"读取配置文件“{_configFilePath}”失败：JSON 非法，"
                + $"第 {lineNumber} 行、第 {bytePosition} 字节；"
                + exception.Message);
            return false;
        }
        catch (Exception exception)
        {
            _logService.Error(
                $"读取配置文件“{_configFilePath}”失败。",
                exception);
            return false;
        }
    }

    // 自动创建配置目录，失败时记录明确日志。
    private bool EnsureConfigDirectory()
    {
        if (_configDirectory.Length == 0)
        {
            _logService.Error(
                "创建配置目录失败：配置目录路径为空或无效。");
            return false;
        }

        try
        {
            Directory.CreateDirectory(_configDirectory);
            return true;
        }
        catch (Exception exception)
        {
            _logService.Error(
                $"创建配置目录“{_configDirectory}”失败。",
                exception);
            return false;
        }
    }

    // 先写同目录临时文件，再用 File.Replace 原子替换；旧文件保留为 .bak。
    private void SaveAtomically(string json)
    {
        var temporaryFilePath = Path.Combine(
            _configDirectory,
            $".{ConfigFileName}.{Guid.NewGuid():N}.tmp");
        var backupFilePath = Path.Combine(
            _configDirectory,
            ConfigBackupFileName);
        var utf8WithoutBom = new UTF8Encoding(
            encoderShouldEmitUTF8Identifier: false);

        try
        {
            using (var stream = new FileStream(
                       temporaryFilePath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 4096,
                       FileOptions.WriteThrough))
            {
                var bytes = utf8WithoutBom.GetBytes(json);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(_configFilePath))
            {
                File.Replace(
                    temporaryFilePath,
                    _configFilePath,
                    backupFilePath,
                    ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(temporaryFilePath, _configFilePath);
            }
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

    private void LogImportErrors(LegacyConfigImportResult result)
    {
        foreach (var error in result.Errors)
        {
            _logService.Error(error);
        }
    }

    private void AddImportError(
        LegacyConfigImportResult result,
        string message)
    {
        result.Succeeded = false;
        result.Errors.Add(message);
    }
}

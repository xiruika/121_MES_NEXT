using System.Security.Cryptography;
using System.Text;
using Mes121.App.Services;
using Mes121.Contracts.Logging;

namespace Mes121.ConfigImporter;

internal static class Program
{
    private static readonly string[] MigratedSourceFiles =
    {
        @"SysParam\SysParam.ini",
        @"MesParam\MesParam.xml",
        @"MesParam\ObtainProcessParData.ini",
        @"ServerNet.xml",
        @"PLC\PLCCom.ini"
    };

    private static int Main(string[] args)
    {
        if (!TryParseOptions(args, out var options, out var error))
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine();
            PrintUsage();
            return 2;
        }

        if (options.ShowHelp)
        {
            PrintUsage();
            return 0;
        }

        try
        {
            return RunConversion(options);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"转换失败：{exception.Message}");
            return 1;
        }
    }

    private static int RunConversion(ConversionOptions options)
    {
        var legacyConfigDirectory = Path.GetFullPath(
            options.LegacyConfigDirectory);
        var outputConfigDirectory = Path.GetFullPath(options.OutputDirectory);

        if (!Directory.Exists(legacyConfigDirectory))
        {
            throw new DirectoryNotFoundException(
                $"旧配置目录不存在：{legacyConfigDirectory}");
        }

        EnsureOutputOutsideLegacyConfiguration(
            legacyConfigDirectory,
            outputConfigDirectory);
        Directory.CreateDirectory(outputConfigDirectory);

        var evidenceDirectory = Path.Combine(
            outputConfigDirectory,
            "Migration",
            $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-"
            + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(evidenceDirectory);

        var sourceBackupDirectory = Path.Combine(
            evidenceDirectory,
            "source-backup");
        Directory.CreateDirectory(sourceBackupDirectory);

        var configFilePath = Path.Combine(
            outputConfigDirectory,
            "settings.json");
        var report = new MigrationReport
        {
            LegacyConfigDirectory = legacyConfigDirectory,
            NewConfigFilePath = configFilePath,
            EvidenceDirectory = evidenceDirectory,
            SourceBackupDirectory = sourceBackupDirectory
        };

        var sourceFiles = GetSourceFilePaths(legacyConfigDirectory);
        var beforeHashes = CaptureHashes(sourceFiles);
        var consoleLog = new ConsoleLogService();
        string? previousConfigBackupPath = null;

        try
        {
            report.SourceFiles.AddRange(CopySourceBackups(
                legacyConfigDirectory,
                sourceBackupDirectory,
                sourceFiles,
                beforeHashes));

            if (File.Exists(configFilePath))
            {
                if (!options.Overwrite)
                {
                    report.FailedFields.Add(
                        $"新配置已存在，未写入且未覆盖：{configFilePath}。"
                        + "请明确使用 --overwrite。");
                    FinalizeReport(report, sourceFiles, beforeHashes);
                    return WriteReportAndReturn(report, consoleLog);
                }

                var previousConfigDirectory = Path.Combine(
                    evidenceDirectory,
                    "previous-new-config");
                Directory.CreateDirectory(previousConfigDirectory);
                previousConfigBackupPath = Path.Combine(
                    previousConfigDirectory,
                    "settings.json");
                File.Copy(
                    configFilePath,
                    previousConfigBackupPath,
                    overwrite: false);
            }

            var configService = new ConfigService(
                consoleLog,
                outputConfigDirectory);
            var result = LegacyConfigImporter.Import(
                legacyConfigDirectory,
                configService,
                consoleLog,
                overwriteExisting: true);

            report.Warnings.AddRange(result.Warnings);
            report.FailedFields.AddRange(result.Errors);
            report.IgnoredFields.AddRange(result.IgnoredFields.Select(
                ToFieldReferenceReport));
            report.DefaultedFields.AddRange(result.DefaultFields.Select(
                ToFieldReferenceReport));
            report.PendingFields.AddRange(result.PendingFields.Select(
                ToFieldReferenceReport));

            if (result.Succeeded)
            {
                VerifyConvertedFields(
                    configService,
                    result,
                    report);
            }
        }
        catch (Exception exception)
        {
            report.FailedFields.Add(
                $"转换执行异常：{exception.Message}");
        }

        report.PreviousNewConfigBackupPath = previousConfigBackupPath;
        FinalizeReport(report, sourceFiles, beforeHashes);
        return WriteReportAndReturn(report, consoleLog);
    }

    private static void VerifyConvertedFields(
        ConfigService configService,
        LegacyConfigImportResult result,
        MigrationReport report)
    {
        var missingSentinel =
            $"__MIGRATION_MISSING_{Guid.NewGuid():N}__";

        foreach (var item in result.Values.OrderBy(
                     item => item.Key,
                     StringComparer.Ordinal))
        {
            var actualValue = configService.GetString(
                item.Key,
                missingSentinel);
            var verified = string.Equals(
                item.Value,
                actualValue,
                StringComparison.Ordinal);
            if (!verified)
            {
                report.FailedFields.Add(
                    $"字段回读不一致：{item.Key}");
            }

            report.ConvertedFields.Add(new ConvertedFieldReport(
                GetSourceFileForTargetKey(item.Key),
                item.Key,
                HashText(item.Value),
                HashText(actualValue),
                verified));
        }
    }

    private static void FinalizeReport(
        MigrationReport report,
        IReadOnlyList<string> sourceFiles,
        IReadOnlyDictionary<string, string> beforeHashes)
    {
        var afterHashes = CaptureHashes(sourceFiles);
        report.SourceIntegrityVerified =
            beforeHashes.Count == afterHashes.Count
            && beforeHashes.All(item =>
                afterHashes.TryGetValue(item.Key, out var afterHash)
                && string.Equals(
                    item.Value,
                    afterHash,
                    StringComparison.Ordinal));
        if (!report.SourceIntegrityVerified)
        {
            report.FailedFields.Add(
                "旧配置文件在转换期间发生变化或无法重新读取，源文件完整性校验失败。");
        }

        report.Summary.Converted = report.ConvertedFields.Count;
        report.Summary.Verified = report.ConvertedFields.Count(
            field => field.Verified);
        report.Summary.Ignored = report.IgnoredFields.Count;
        report.Summary.Failed = report.FailedFields.Count;
        report.Summary.Defaulted = report.DefaultedFields.Count;
        report.Summary.Pending = report.PendingFields.Count;
        if (report.Summary.Converted == 0)
        {
            report.FailedFields.Add("没有成功转换任何字段。");
            report.Summary.Failed = report.FailedFields.Count;
        }

        report.Succeeded =
            report.Summary.Converted > 0
            && report.Summary.Verified == report.Summary.Converted
            && report.Summary.Failed == 0
            && report.SourceIntegrityVerified;
    }

    private static int WriteReportAndReturn(
        MigrationReport report,
        ConsoleLogService consoleLog)
    {
        var (jsonPath, markdownPath) = MigrationReportWriter.Write(
            report,
            report.EvidenceDirectory);

        Console.WriteLine(
            report.Succeeded
                ? "旧 MES 配置转换成功。"
                : "旧 MES 配置转换失败。");
        Console.WriteLine($"新配置：{report.NewConfigFilePath}");
        Console.WriteLine($"报告：{jsonPath}");
        Console.WriteLine($"摘要：{markdownPath}");
        Console.WriteLine(
            $"字段：成功 {report.Summary.Converted}，"
            + $"忽略 {report.Summary.Ignored}，"
            + $"失败 {report.Summary.Failed}，"
            + $"默认值 {report.Summary.Defaulted}，"
            + $"待确认 {report.Summary.Pending}。");

        if (!report.Succeeded)
        {
            foreach (var error in report.FailedFields)
            {
                Console.Error.WriteLine($"ERROR: {error}");
            }

            foreach (var error in consoleLog.Errors)
            {
                Console.Error.WriteLine($"LOG ERROR: {error}");
            }
        }

        return report.Succeeded ? 0 : 1;
    }

    private static IReadOnlyList<SourceFileManifestEntry> CopySourceBackups(
        string legacyConfigDirectory,
        string sourceBackupDirectory,
        IReadOnlyList<string> sourceFiles,
        IReadOnlyDictionary<string, string> sourceHashes)
    {
        var entries = new List<SourceFileManifestEntry>();
        var userInfoPath = GetUserInfoPath(legacyConfigDirectory);

        foreach (var sourceFilePath in sourceFiles)
        {
            var hash = sourceHashes[sourceFilePath];
            if (string.Equals(
                    sourceFilePath,
                    userInfoPath,
                    StringComparison.OrdinalIgnoreCase))
            {
                entries.Add(new SourceFileManifestEntry(
                    sourceFilePath,
                    hash,
                    new FileInfo(sourceFilePath).Length,
                    CopiedToBackup: false,
                    BackupPath: null,
                    Note: "账号文件含旧凭据，保留原地且不复制到普通备份目录。"));
                continue;
            }

            var relativePath = Path.GetRelativePath(
                legacyConfigDirectory,
                sourceFilePath);
            var backupPath = Path.Combine(
                sourceBackupDirectory,
                relativePath);
            Directory.CreateDirectory(
                Path.GetDirectoryName(backupPath)!);
            File.Copy(sourceFilePath, backupPath, overwrite: false);

            entries.Add(new SourceFileManifestEntry(
                sourceFilePath,
                hash,
                new FileInfo(sourceFilePath).Length,
                CopiedToBackup: true,
                BackupPath: backupPath,
                Note: null));
        }

        return entries;
    }

    private static List<string> GetSourceFilePaths(
        string legacyConfigDirectory)
    {
        var sourceFiles = MigratedSourceFiles
            .Select(relativePath => Path.Combine(
                legacyConfigDirectory,
                relativePath))
            .Where(File.Exists)
            .ToList();
        var userInfoPath = GetUserInfoPath(legacyConfigDirectory);
        if (File.Exists(userInfoPath))
        {
            sourceFiles.Add(userInfoPath);
        }

        return sourceFiles
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string GetUserInfoPath(string legacyConfigDirectory)
    {
        var parentDirectory = Path.GetDirectoryName(
            legacyConfigDirectory);
        return string.IsNullOrWhiteSpace(parentDirectory)
            ? string.Empty
            : Path.Combine(parentDirectory, "UserInfo.ini");
    }

    private static Dictionary<string, string> CaptureHashes(
        IReadOnlyList<string> sourceFiles)
    {
        return sourceFiles.ToDictionary(
            filePath => filePath,
            filePath => HashFile(filePath),
            StringComparer.OrdinalIgnoreCase);
    }

    private static string HashFile(string filePath)
    {
        return Convert.ToHexString(
            SHA256.HashData(File.ReadAllBytes(filePath)));
    }

    private static string HashText(string value)
    {
        return Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }

    private static string GetSourceFileForTargetKey(string targetKey)
    {
        if (targetKey.StartsWith(
                "PublicVar.",
                StringComparison.Ordinal))
        {
            return @"SysParam\SysParam.ini";
        }

        if (targetKey.StartsWith(
                "ObtainProcessParData.",
                StringComparison.Ordinal))
        {
            return @"MesParam\ObtainProcessParData.ini";
        }

        if (targetKey.StartsWith(
                "MesParam.",
                StringComparison.Ordinal))
        {
            return @"MesParam\MesParam.xml";
        }

        if (targetKey.StartsWith(
                "ServerNet.",
                StringComparison.Ordinal))
        {
            return "ServerNet.xml";
        }

        if (targetKey.StartsWith(
                "PLCCom.",
                StringComparison.Ordinal))
        {
            return @"PLC\PLCCom.ini";
        }

        return "unknown";
    }

    private static FieldReferenceReport ToFieldReferenceReport(
        LegacyConfigFieldReference reference)
    {
        return new FieldReferenceReport(
            reference.SourceFile,
            reference.Field,
            reference.Reason);
    }

    private static void EnsureOutputOutsideLegacyConfiguration(
        string legacyConfigDirectory,
        string outputConfigDirectory)
    {
        var protectedRoots = new List<string>
        {
            legacyConfigDirectory
        };
        var parentDirectory = Path.GetDirectoryName(
            legacyConfigDirectory);
        if (!string.IsNullOrWhiteSpace(parentDirectory))
        {
            protectedRoots.Add(parentDirectory);
        }

        if (protectedRoots.Any(root =>
                IsSameOrChildPath(outputConfigDirectory, root)))
        {
            throw new InvalidOperationException(
                "输出目录不能位于旧项目配置目录或其父目录中，以避免修改旧项目。");
        }
    }

    private static bool IsSameOrChildPath(
        string candidatePath,
        string rootPath)
    {
        var normalizedCandidate = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(candidatePath));
        var normalizedRoot = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(rootPath));

        return normalizedCandidate.Equals(
                   normalizedRoot,
                   StringComparison.OrdinalIgnoreCase)
               || normalizedCandidate.StartsWith(
                   normalizedRoot + Path.DirectorySeparatorChar,
                   StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseOptions(
        string[] arguments,
        out ConversionOptions options,
        out string error)
    {
        var parsedOptions = new ConversionOptions();
        error = string.Empty;

        for (var index = 0; index < arguments.Length; index++)
        {
            var argument = arguments[index];
            switch (argument)
            {
                case "--help":
                case "-h":
                    parsedOptions.ShowHelp = true;
                    break;
                case "--overwrite":
                    parsedOptions.Overwrite = true;
                    break;
                case "--legacy-config":
                    if (++index >= arguments.Length
                        || string.IsNullOrWhiteSpace(arguments[index]))
                    {
                        error = "--legacy-config 缺少目录参数。";
                        options = parsedOptions;
                        return false;
                    }

                    parsedOptions.LegacyConfigDirectory = arguments[index];
                    break;
                case "--output":
                    if (++index >= arguments.Length
                        || string.IsNullOrWhiteSpace(arguments[index]))
                    {
                        error = "--output 缺少目录参数。";
                        options = parsedOptions;
                        return false;
                    }

                    parsedOptions.OutputDirectory = arguments[index];
                    break;
                default:
                    error = $"无法识别的参数：{argument}";
                    options = parsedOptions;
                    return false;
            }
        }

        options = parsedOptions;
        if (options.ShowHelp)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(options.LegacyConfigDirectory)
            || string.IsNullOrWhiteSpace(options.OutputDirectory))
        {
            error = "必须同时指定 --legacy-config 和 --output。";
            return false;
        }

        return true;
    }

    private static void PrintUsage()
    {
        Console.WriteLine(
            """
            121MES 旧配置导入工具

            用法：
              dotnet run --project tools/121MES.ConfigImporter -- \
                --legacy-config <旧 SysConfig 目录> \
                --output <新配置目录> \
                [--overwrite]

            参数：
              --legacy-config  旧项目 MESAPP\bin\Debug\SysConfig 目录。
              --output         新 settings.json 所在目录。
              --overwrite      新配置已存在时明确允许替换；旧的新配置会先备份。
              --help           显示帮助。

            工具只读旧配置，并在输出目录的 Migration 子目录保存源文件备份、
            源文件哈希清单、JSON 报告和 Markdown 报告。
            """);
    }

    private sealed class ConsoleLogService : ILogService
    {
        internal List<string> Errors { get; } = new();

        public void Info(string message)
        {
            Console.WriteLine($"INFO: {message}");
        }

        public void Error(string message)
        {
            Errors.Add(message);
            Console.Error.WriteLine($"ERROR: {message}");
        }

        public void Error(Exception exception)
        {
            Error(exception.ToString());
        }

        public void Error(string message, Exception exception)
        {
            Error($"{message} {exception}");
        }
    }

    private sealed class ConversionOptions
    {
        internal bool ShowHelp { get; set; }

        internal bool Overwrite { get; set; }

        internal string LegacyConfigDirectory { get; set; } = string.Empty;

        internal string OutputDirectory { get; set; } = string.Empty;
    }
}

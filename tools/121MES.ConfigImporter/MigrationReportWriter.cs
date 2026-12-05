using System.Text;
using System.Text.Json;

namespace Mes121.ConfigImporter;

internal static class MigrationReportWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private static readonly UTF8Encoding Utf8WithoutBom = new(
        encoderShouldEmitUTF8Identifier: false);

    internal static (string JsonPath, string MarkdownPath) Write(
        MigrationReport report,
        string evidenceDirectory)
    {
        var jsonPath = Path.Combine(
            evidenceDirectory,
            "conversion-report.json");
        var markdownPath = Path.Combine(
            evidenceDirectory,
            "conversion-report.md");

        File.WriteAllText(
            jsonPath,
            JsonSerializer.Serialize(report, JsonOptions),
            Utf8WithoutBom);
        File.WriteAllText(
            markdownPath,
            CreateMarkdown(report),
            Utf8WithoutBom);

        return (jsonPath, markdownPath);
    }

    private static string CreateMarkdown(MigrationReport report)
    {
        var markdown = new StringBuilder();
        markdown.AppendLine("# 旧 MES 配置转换报告");
        markdown.AppendLine();
        markdown.AppendLine($"- 生成时间：{report.GeneratedAt}");
        markdown.AppendLine($"- 转换结果：{(report.Succeeded ? "成功" : "失败")}");
        markdown.AppendLine(
            $"- 旧文件完整性：{(report.SourceIntegrityVerified ? "通过" : "失败")}");
        markdown.AppendLine($"- 旧配置目录：`{report.LegacyConfigDirectory}`");
        markdown.AppendLine($"- 新配置文件：`{report.NewConfigFilePath}`");
        markdown.AppendLine($"- 证据目录：`{report.EvidenceDirectory}`");
        markdown.AppendLine();

        markdown.AppendLine("## 汇总");
        markdown.AppendLine();
        markdown.AppendLine("| 项目 | 数量 |");
        markdown.AppendLine("| --- | ---: |");
        markdown.AppendLine($"| 成功转换 | {report.Summary.Converted} |");
        markdown.AppendLine($"| 回读一致 | {report.Summary.Verified} |");
        markdown.AppendLine($"| 忽略字段 | {report.Summary.Ignored} |");
        markdown.AppendLine($"| 失败字段 | {report.Summary.Failed} |");
        markdown.AppendLine($"| 默认值补充 | {report.Summary.Defaulted} |");
        markdown.AppendLine($"| 待确认字段 | {report.Summary.Pending} |");
        markdown.AppendLine();

        AppendConvertedFields(markdown, report);
        AppendFieldReferences(
            markdown,
            "忽略字段",
            report.IgnoredFields);
        AppendFailedFields(markdown, report.FailedFields);
        AppendFieldReferences(
            markdown,
            "默认值补充",
            report.DefaultedFields);
        AppendFieldReferences(
            markdown,
            "待确认字段",
            report.PendingFields);
        AppendList(markdown, "警告", report.Warnings);
        AppendSourceFiles(markdown, report.SourceFiles);

        return markdown.ToString();
    }

    private static void AppendConvertedFields(
        StringBuilder markdown,
        MigrationReport report)
    {
        markdown.AppendLine("## 成功转换字段");
        markdown.AppendLine();
        markdown.AppendLine("| 目标键 | 来源文件 | 回读一致 |");
        markdown.AppendLine("| --- | --- | --- |");

        foreach (var field in report.ConvertedFields)
        {
            markdown.AppendLine(
                $"| `{EscapeMarkdown(field.TargetKey)}` | "
                + $"`{EscapeMarkdown(field.SourceFile)}` | "
                + $"{(field.Verified ? "是" : "否")} |");
        }

        markdown.AppendLine();
    }

    private static void AppendFieldReferences(
        StringBuilder markdown,
        string title,
        IReadOnlyList<FieldReferenceReport> fields)
    {
        markdown.AppendLine($"## {title}");
        markdown.AppendLine();

        if (fields.Count == 0)
        {
            markdown.AppendLine("无。");
            markdown.AppendLine();
            return;
        }

        markdown.AppendLine("| 字段 | 来源文件 | 原因 |");
        markdown.AppendLine("| --- | --- | --- |");
        foreach (var field in fields)
        {
            markdown.AppendLine(
                $"| `{EscapeMarkdown(field.Field)}` | "
                + $"`{EscapeMarkdown(field.SourceFile)}` | "
                + $"{EscapeMarkdown(field.Reason)} |");
        }

        markdown.AppendLine();
    }

    private static void AppendList(
        StringBuilder markdown,
        string title,
        IReadOnlyList<string> items)
    {
        markdown.AppendLine($"## {title}");
        markdown.AppendLine();

        if (items.Count == 0)
        {
            markdown.AppendLine("无。");
            markdown.AppendLine();
            return;
        }

        foreach (var item in items)
        {
            markdown.AppendLine($"- {EscapeMarkdown(item)}");
        }

        markdown.AppendLine();
    }

    private static void AppendFailedFields(
        StringBuilder markdown,
        IReadOnlyList<string> failedFields)
    {
        AppendList(markdown, "失败字段", failedFields);
    }

    private static void AppendSourceFiles(
        StringBuilder markdown,
        IReadOnlyList<SourceFileManifestEntry> sourceFiles)
    {
        markdown.AppendLine("## 原始配置清单");
        markdown.AppendLine();
        markdown.AppendLine("| 文件 | SHA-256 | 备份 |");
        markdown.AppendLine("| --- | --- | --- |");

        foreach (var sourceFile in sourceFiles)
        {
            markdown.AppendLine(
                $"| `{EscapeMarkdown(sourceFile.Path)}` | "
                + $"`{sourceFile.Sha256}` | "
                + $"{(sourceFile.CopiedToBackup ? "是" : "否")} |");
        }

        markdown.AppendLine();
    }

    private static string EscapeMarkdown(string value)
    {
        return value
            .Replace("|", "\\|", StringComparison.Ordinal)
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal);
    }
}

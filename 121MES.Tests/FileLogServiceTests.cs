using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Mes121.App.Services;
using Xunit;

namespace Mes121.Tests;

public sealed class FileLogServiceTests
{
    private const string TestMachineNumber = "TEST-CY102";
    private static readonly Encoding LegacyEncoding = CreateLegacyEncoding();

    /// <summary>
    /// 验证 1000 条并发日志在正常释放时全部按日期目录写入。
    /// </summary>
    [Fact]
    public void ConcurrentWrites_AreDrainedToTheDatedLegacyLogFile()
    {
        const int workerCount = 10;
        const int writesPerWorker = 100;
        const int expectedLogCount = workerCount * writesPerWorker;
        var testDirectory = CreateTestDirectory();

        try
        {
            using (var log = new FileLogService(
                       testDirectory,
                       TestMachineNumber,
                       "测试来源"))
            {
                Assert.Equal(
                    Path.GetFullPath(testDirectory),
                    log.LogDirectory);

                Parallel.For(0, workerCount, worker =>
                {
                    for (var index = 0; index < writesPerWorker; index++)
                    {
                        log.Info($"并发日志-{worker}-{index}");
                    }
                });
            }

            var logFilePath = Assert.Single(
                Directory.GetFiles(
                    testDirectory,
                    "*.csv",
                    SearchOption.AllDirectories));
            var dateDirectory = Path.GetDirectoryName(logFilePath)!;
            Assert.Matches(
                @"^\d{4}-\d{2}-\d{2}$",
                Path.GetFileName(dateDirectory));
            Assert.Matches(
                @"^TEST-CY102_系统日志_\d{8}\.csv$",
                Path.GetFileName(logFilePath));

            var fileText = File.ReadAllText(logFilePath, LegacyEncoding);
            var lines = File.ReadAllLines(logFilePath, LegacyEncoding);

            Assert.StartsWith("时间,类型,描述,来源,\r\n", fileText);
            Assert.Equal(expectedLogCount + 1, lines.Length);
            Assert.All(lines.Skip(1), line => Assert.EndsWith(",", line));
            Assert.False(fileText.EndsWith("\r\n", StringComparison.Ordinal));

            for (var worker = 0; worker < workerCount; worker++)
            {
                for (var index = 0; index < writesPerWorker; index++)
                {
                    Assert.Contains($"并发日志-{worker}-{index},", fileText);
                }
            }
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    /// <summary>
    /// 验证异步释放会等待队列中的日志完成落盘。
    /// </summary>
    [Fact]
    public async Task DisposeAsync_DrainsQueuedWrites()
    {
        const int expectedLogCount = 100;
        var testDirectory = CreateTestDirectory();
        FileLogService? log = null;

        try
        {
            log = new FileLogService(
                testDirectory,
                TestMachineNumber,
                "异步测试");

            for (var index = 0; index < expectedLogCount; index++)
            {
                log.Info($"异步日志-{index}");
            }

            await log.DisposeAsync();

            var logFilePath = Assert.Single(
                Directory.GetFiles(
                    testDirectory,
                    "*.csv",
                    SearchOption.AllDirectories));
            var lines = File.ReadAllLines(logFilePath, LegacyEncoding);

            Assert.Equal(expectedLogCount + 1, lines.Length);
            Assert.Contains("异步日志-99,", lines[^1], StringComparison.Ordinal);
        }
        finally
        {
            if (log is not null)
            {
                await log.DisposeAsync();
            }

            Directory.Delete(testDirectory, recursive: true);
        }
    }

    /// <summary>
    /// 验证系统日志保持旧版编码、列格式、来源和完整异常信息。
    /// </summary>
    [Fact]
    public void Error_WritesLegacyColumnsAndCompleteExceptionDetails()
    {
        var testDirectory = CreateTestDirectory();

        try
        {
            var exception = CreateExceptionWithStack();

            using (var log = new FileLogService(
                       testDirectory,
                       TestMachineNumber,
                       "默认来源"))
            {
                log.Info("普通,信息", "设备");
                log.Alarm("温度报警", "PLC");
                log.Error("业务失败", exception, "MES接口");
            }

            var logFilePath = Assert.Single(
                Directory.GetFiles(
                    testDirectory,
                    "*.csv",
                    SearchOption.AllDirectories));
            var fileText = File.ReadAllText(logFilePath, LegacyEncoding);

            Assert.StartsWith("时间,类型,描述,来源,\r\n", fileText);
            Assert.True(Regex.IsMatch(
                fileText,
                @"^\d{2}:\d{2}:\d{2}:\d{3},信息,普通，信息,设备,\r?$",
                RegexOptions.Multiline));
            Assert.True(Regex.IsMatch(
                fileText,
                @"^\d{2}:\d{2}:\d{2}:\d{3},报警,温度报警,PLC,\r?$",
                RegexOptions.Multiline));
            Assert.Contains(
                ",错误,业务失败\r\nSystem.InvalidOperationException: 外层异常",
                fileText,
                StringComparison.Ordinal);
            Assert.Contains(
                "---> System.ApplicationException: 内部异常",
                fileText,
                StringComparison.Ordinal);
            Assert.Contains(
                nameof(CreateExceptionWithStack),
                fileText,
                StringComparison.Ordinal);
            Assert.EndsWith(",MES接口,", fileText, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    /// <summary>
    /// 验证日志目录或文件写入失败时不会向调用方抛出异常。
    /// </summary>
    [Fact]
    public void WriteFailure_DoesNotThrow()
    {
        var testDirectory = CreateTestDirectory();

        try
        {
            var blockedPath = Path.Combine(testDirectory, "blocked");
            File.WriteAllText(
                blockedPath,
                "This file intentionally blocks directory creation.");
            var invalidLogDirectory = Path.Combine(blockedPath, "Logs");

            var exception = Record.Exception(() =>
            {
                using var log = new FileLogService(
                    invalidLogDirectory,
                    TestMachineNumber);

                log.Info("普通信息");
                log.Alarm("报警信息");
                log.Error("错误信息");
                log.Error(new InvalidOperationException("异常对象"));
            });

            Assert.Null(exception);
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    private static string CreateTestDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "121MES.Next.Tests",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(directory);
        return directory;
    }

    private static Exception CreateExceptionWithStack()
    {
        try
        {
            throw new InvalidOperationException(
                "外层异常",
                new ApplicationException("内部异常"));
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private static Encoding CreateLegacyEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding("gb2312");
    }
}

using System.IO;
using Mes121.App.Services;
using Xunit;

namespace Mes121.Tests;

public sealed class FileLogServiceTests
{
    /// <summary>
    /// 验证多个后台任务并发写入时能够按日期完整保存日志。
    /// </summary>
    [Fact]
    public void ConcurrentWrites_AreSavedToTheDatedLogFile()
    {
        const int workerCount = 8;
        const int writesPerWorker = 25;
        var testDirectory = CreateTestDirectory();

        try
        {
            using (var log = new FileLogService(testDirectory))
            {
                Parallel.For(0, workerCount, worker =>
                {
                    for (var index = 0; index < writesPerWorker; index++)
                    {
                        log.Info($"信息日志-{worker}-{index}");
                        log.Error(
                            $"错误日志-{worker}-{index}",
                            new InvalidOperationException($"测试异常-{worker}-{index}"));
                    }
                });
            }

            var expectedFileName = $"{DateTime.Now:yyyy-MM-dd}.log";
            var logFilePath = Path.Combine(testDirectory, expectedFileName);
            var lines = File.ReadAllLines(logFilePath);

            Assert.Equal(workerCount * writesPerWorker, lines.Count(line => line.Contains("] [INFO] ")));
            Assert.Equal(workerCount * writesPerWorker, lines.Count(line => line.Contains("] [ERROR] ")));
            Assert.Contains(lines, line => line.Contains("信息日志-0-0"));
            Assert.Contains(lines, line => line.Contains("测试异常-0-0"));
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
            File.WriteAllText(blockedPath, "This file intentionally blocks directory creation.");
            var invalidLogDirectory = Path.Combine(blockedPath, "Logs");

            using var log = new FileLogService(invalidLogDirectory);

            var exception = Record.Exception(() =>
            {
                log.Info("普通信息");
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
}

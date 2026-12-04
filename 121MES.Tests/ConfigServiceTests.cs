using System.IO;
using Mes121.App.Services;
using Mes121.Contracts.Logging;
using Xunit;

namespace Mes121.Tests;

public sealed class ConfigServiceTests
{
    [Fact]
    public void MissingConfig_ReturnsDefaultValueAndCreatesConfigDirectory()
    {
        var testDirectory = CreateTestDirectory();
        var configDirectory = Path.Combine(testDirectory, "Config");

        try
        {
            var logService = new TestLogService();
            var configService = new ConfigService(logService, configDirectory);

            var value = configService.GetString("MissingKey", "默认值");

            Assert.Equal("默认值", value);
            Assert.True(Directory.Exists(configDirectory));
            Assert.Empty(logService.Errors);
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    [Fact]
    public void SavedConfig_CanBeReadAfterServiceIsRecreated()
    {
        var testDirectory = CreateTestDirectory();
        var configDirectory = Path.Combine(testDirectory, "Config");

        try
        {
            var firstService = new ConfigService(new TestLogService(), configDirectory);

            var saved = firstService.SaveString("SystemName", "121MES 制造执行系统");

            Assert.True(saved);
            Assert.True(File.Exists(Path.Combine(configDirectory, "settings.json")));

            var restartedService = new ConfigService(new TestLogService(), configDirectory);
            var value = restartedService.GetString("SystemName", "默认名称");

            Assert.Equal("121MES 制造执行系统", value);
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    [Fact]
    public void InvalidConfig_ReturnsDefaultValueAndLogsReadFailure()
    {
        var testDirectory = CreateTestDirectory();
        var configDirectory = Path.Combine(testDirectory, "Config");

        try
        {
            Directory.CreateDirectory(configDirectory);
            File.WriteAllText(
                Path.Combine(configDirectory, "settings.json"),
                "{ invalid json");

            var logService = new TestLogService();
            var configService = new ConfigService(logService, configDirectory);

            var exception = Record.Exception(() =>
            {
                var value = configService.GetString("SystemName", "默认名称");
                Assert.Equal("默认名称", value);
            });

            Assert.Null(exception);
            Assert.Contains(logService.Errors, error => error.Contains("读取配置文件"));
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    [Fact]
    public void SaveFailure_ReturnsFalseAndLogsWithoutThrowing()
    {
        var testDirectory = CreateTestDirectory();

        try
        {
            var blockedPath = Path.Combine(testDirectory, "blocked");
            File.WriteAllText(blockedPath, "This file intentionally blocks directory creation.");
            var configDirectory = Path.Combine(blockedPath, "Config");
            var logService = new TestLogService();
            var configService = new ConfigService(logService, configDirectory);

            var exception = Record.Exception(() =>
            {
                var saved = configService.SaveString("SystemName", "121MES");
                Assert.False(saved);
            });

            Assert.Null(exception);
            Assert.NotEmpty(logService.Errors);
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    [Fact]
    public void InvalidConfigPath_DoesNotThrow()
    {
        var logService = new TestLogService();

        var exception = Record.Exception(() =>
        {
            var configService = new ConfigService(logService, "\0");

            Assert.Equal("默认值", configService.GetString("SystemName", "默认值"));
            Assert.False(configService.SaveString("SystemName", "121MES"));
        });

        Assert.Null(exception);
        Assert.NotEmpty(logService.Errors);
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

    private sealed class TestLogService : ILogService
    {
        public List<string> Errors { get; } = new();

        public void Info(string message)
        {
        }

        public void Error(string message)
        {
            Errors.Add(message);
        }

        public void Error(Exception exception)
        {
            Errors.Add(exception.Message);
        }

        public void Error(string message, Exception exception)
        {
            Errors.Add($"{message} {exception.Message}");
        }
    }
}

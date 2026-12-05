using System.IO;
using System.Text;
using System.Text.Json;
using Mes121.App.Services;
using Mes121.ConfigImporter;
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
            var configFilePath = Path.Combine(
                configDirectory,
                "settings.json");
            const string invalidJson = "{ invalid json";
            File.WriteAllText(
                configFilePath,
                invalidJson);

            var logService = new TestLogService();
            var configService = new ConfigService(logService, configDirectory);

            var exception = Record.Exception(() =>
            {
                var value = configService.GetString("SystemName", "默认名称");
                Assert.Equal("默认名称", value);
            });

            Assert.Null(exception);
            Assert.Contains(
                logService.Errors,
                error => error.Contains(
                        "读取配置文件",
                        StringComparison.Ordinal)
                    && error.Contains(
                        "JSON 非法",
                        StringComparison.Ordinal)
                    && error.Contains(
                        "settings.json",
                        StringComparison.Ordinal));
            Assert.False(configService.SaveString("SystemName", "新值"));
            Assert.Equal(
                invalidJson,
                File.ReadAllText(configFilePath, Encoding.UTF8));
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

    [Fact]
    public void MissingField_ReturnsDefaultValue()
    {
        var testDirectory = CreateTestDirectory();
        var configDirectory = Path.Combine(testDirectory, "Config");

        try
        {
            var configService = new ConfigService(
                new TestLogService(),
                configDirectory);
            Assert.True(configService.SaveString("ExistingKey", "ExistingValue"));

            var value = configService.GetString(
                "MissingField",
                "FallbackValue");

            Assert.Equal("FallbackValue", value);
            Assert.Equal("ExistingValue", configService.GetString(
                "ExistingKey",
                "FallbackValue"));
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    [Fact]
    public void SaveAtomically_PreservesPreviousFileAsBackup()
    {
        var testDirectory = CreateTestDirectory();
        var configDirectory = Path.Combine(testDirectory, "Config");

        try
        {
            var configService = new ConfigService(
                new TestLogService(),
                configDirectory);

            Assert.True(configService.SaveString("First", "1"));
            Assert.True(configService.SaveString("Second", "2"));

            var backupPath = Path.Combine(
                configDirectory,
                "settings.json.bak");
            Assert.True(File.Exists(backupPath));

            var backup = JsonSerializer.Deserialize<
                Dictionary<string, string?>>(
                File.ReadAllText(backupPath, Encoding.UTF8));
            Assert.NotNull(backup);
            Assert.Equal("1", backup["First"]);
            Assert.False(backup.ContainsKey("Second"));

            var restartedService = new ConfigService(
                new TestLogService(),
                configDirectory);
            Assert.Equal("1", restartedService.GetString("First", ""));
            Assert.Equal("2", restartedService.GetString("Second", ""));
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    [Fact]
    public void UserInfoRoles_RemainPendingAndCredentialsAreNotImported()
    {
        var testDirectory = CreateTestDirectory();
        var configDirectory = Path.Combine(testDirectory, "Config");
        var legacyConfigDirectory = Path.Combine(testDirectory, "Legacy");

        try
        {
            CopyDirectory(GetLegacyConfigRoot(), legacyConfigDirectory);
            File.WriteAllText(
                Path.Combine(testDirectory, "UserInfo.ini"),
                """
                [UserInfo]
                E_Developer=FIXTURE_DES_VALUE_1
                E_Administrator=FIXTURE_DES_VALUE_2
                E_Engineer=FIXTURE_DES_VALUE_3
                E_Operator=FIXTURE_DES_VALUE_4
                """,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var logService = new TestLogService();
            var configService = new ConfigService(
                logService,
                configDirectory);
            var result = LegacyConfigImporter.Import(
                legacyConfigDirectory,
                configService,
                logService);

            Assert.True(
                result.Succeeded,
                string.Join(Environment.NewLine, result.Errors));
            Assert.Equal(4, result.PendingFields.Count);
            Assert.All(
                result.PendingFields,
                field => Assert.Contains(
                    "未读取明文",
                    field.Reason,
                    StringComparison.Ordinal));

            var settingsJson = File.ReadAllText(
                Path.Combine(configDirectory, "settings.json"),
                Encoding.UTF8);
            Assert.DoesNotContain(
                "FIXTURE_DES_VALUE",
                settingsJson,
                StringComparison.Ordinal);
            Assert.DoesNotContain(
                "E_Developer",
                settingsJson,
                StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    [Fact]
    public void ImportsS0Configuration_WithExplicitWhitelistAndSeparateMachineNumbers()
    {
        var testDirectory = CreateTestDirectory();
        var configDirectory = Path.Combine(testDirectory, "Config");

        try
        {
            var logService = new TestLogService();
            var configService = new ConfigService(logService, configDirectory);
            var legacyConfigRoot = GetLegacyConfigRoot();
            var originalLegacyFiles = Directory.GetFiles(
                    legacyConfigRoot,
                    "*",
                    SearchOption.AllDirectories)
                .ToDictionary(
                    filePath => filePath,
                    File.ReadAllBytes,
                    StringComparer.Ordinal);

            var result = LegacyConfigImporter.Import(
                legacyConfigRoot,
                configService,
                logService);

            Assert.True(
                result.Succeeded,
                string.Join(Environment.NewLine, result.Errors));
            Assert.True(result.ImportedCount > 150);
            Assert.DoesNotContain(
                result.Warnings,
                warning => warning.Contains(
                    "未识别",
                    StringComparison.Ordinal));
            Assert.Contains(
                result.IgnoredFields,
                field => field.Field == "MqPassword");
            Assert.Contains(
                result.IgnoredFields,
                field => field.Field == "OnlineState");
            Assert.Contains(
                result.IgnoredFields,
                field => field.Field == "通讯测试端口");
            Assert.All(
                originalLegacyFiles,
                item => Assert.Equal(
                    item.Value,
                    File.ReadAllBytes(item.Key)));

            var restartedService = new ConfigService(
                new TestLogService(),
                configDirectory);

            Assert.Equal(
                "CY102_01#",
                restartedService.GetString("PublicVar.MachineNo", ""));
            Assert.Equal(
                "XNY-C3-2F-037",
                restartedService.GetString("MesParam.MachineNo", ""));
            Assert.Equal(
                "D:\\",
                restartedService.GetString("PublicVar.SaveRootPath", ""));
            Assert.Equal(
                "250",
                restartedService.GetString("PublicVar.CycleTime", ""));
            Assert.Equal(
                "False",
                restartedService.GetString(
                    "PublicVar.Enable_ObtainParam",
                    "True"));
            Assert.Equal(
                "http://172.21.30.92:31587/api/luoto-mes/IotController/UserLoginVerify",
                restartedService.GetString(
                    "MesParam.UserLoginVerifyIAddr",
                    ""));
            Assert.Equal(
                "10011",
                restartedService.GetString("MesParam.FactoryNo", ""));
            Assert.Equal(
                "22.5",
                restartedService.GetString(
                    "ObtainProcessParData.AnoCoilTension_Tol",
                    ""));
            Assert.Equal(
                "True",
                restartedService.GetString(
                    "ObtainProcessParData.DataReadFlag",
                    ""));
            Assert.Equal(
                "192.168.3.161",
                restartedService.GetString("ServerNet.NetIP", ""));
            Assert.Equal(
                "8080",
                restartedService.GetString("ServerNet.NetPort", ""));
            Assert.Equal(
                "44818",
                restartedService.GetString(
                    "PLCCom.PLCInfo_Com_Signal.RemotePort",
                    ""));
            Assert.Equal(
                "False",
                restartedService.GetString(
                    "PLCCom.PLCInfo_Com_Signal.IsBindLocal",
                    "True"));

            var intranetJson = restartedService.GetString(
                "MesParam.IntranetInfoDataList",
                "[]");
            using var intranetDocument = JsonDocument.Parse(intranetJson);
            Assert.Contains(
                intranetDocument.RootElement.EnumerateArray(),
                entry => entry.GetProperty("NetIP").GetString()
                    == "192.168.3.161");

            var batteryNgJson = restartedService.GetString(
                "MesParam.BatteryNGTypeList",
                "[]");
            using var batteryNgDocument = JsonDocument.Parse(batteryNgJson);
            Assert.Contains(
                batteryNgDocument.RootElement.EnumerateArray(),
                entry => entry.GetProperty("Id").GetInt32() == -2);

            var settingsJson = File.ReadAllText(
                Path.Combine(configDirectory, "settings.json"),
                Encoding.UTF8);
            Assert.DoesNotContain(
                "\"MesParam.OnlineState\"",
                settingsJson,
                StringComparison.Ordinal);
            Assert.DoesNotContain(
                "\"MesParam.OperateName\"",
                settingsJson,
                StringComparison.Ordinal);
            Assert.DoesNotContain(
                "\"MesParam.MqPassword\"",
                settingsJson,
                StringComparison.Ordinal);
            Assert.DoesNotContain(
                "\"MesParam.Mysqlinfo\"",
                settingsJson,
                StringComparison.Ordinal);
            Assert.DoesNotContain(
                "\"MesParam.AnoCoilCode\"",
                settingsJson,
                StringComparison.Ordinal);
            Assert.DoesNotContain(
                "PLCCom.通讯测试端口",
                settingsJson,
                StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    [Fact]
    public void LegacyImport_DoesNotOverwriteExistingKeysByDefault()
    {
        var testDirectory = CreateTestDirectory();
        var configDirectory = Path.Combine(testDirectory, "Config");

        try
        {
            var logService = new TestLogService();
            var configService = new ConfigService(
                logService,
                configDirectory);
            Assert.True(configService.SaveString(
                "MesParam.MachineNo",
                "NEW-SYSTEM-MACHINE"));

            var skippedResult = LegacyConfigImporter.Import(
                GetLegacyConfigRoot(),
                configService,
                logService);
            Assert.True(skippedResult.Succeeded);
            Assert.Equal(
                "NEW-SYSTEM-MACHINE",
                configService.GetString("MesParam.MachineNo", ""));
            Assert.True(skippedResult.SkippedCount > 0);

            var overwriteResult = LegacyConfigImporter.Import(
                GetLegacyConfigRoot(),
                configService,
                logService,
                overwriteExisting: true);
            Assert.True(overwriteResult.Succeeded);
            Assert.Equal(
                "XNY-C3-2F-037",
                configService.GetString("MesParam.MachineNo", ""));
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    [Fact]
    public void LegacyFieldMissing_UsesDefaultAndReportsWarning()
    {
        var testDirectory = CreateTestDirectory();
        var configDirectory = Path.Combine(testDirectory, "Config");
        var legacyConfigDirectory = Path.Combine(testDirectory, "Legacy");

        try
        {
            CopyDirectory(GetLegacyConfigRoot(), legacyConfigDirectory);
            var sysParamPath = Path.Combine(
                legacyConfigDirectory,
                "SysParam",
                "SysParam.ini");
            var remainingLines = File.ReadAllLines(
                    sysParamPath,
                    Encoding.UTF8)
                .Where(line => !line.StartsWith(
                    "CycleTime=",
                    StringComparison.Ordinal))
                .ToArray();
            File.WriteAllLines(
                sysParamPath,
                remainingLines,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var logService = new TestLogService();
            var configService = new ConfigService(
                logService,
                configDirectory);
            var result = LegacyConfigImporter.Import(
                legacyConfigDirectory,
                configService,
                logService);

            Assert.True(result.Succeeded);
            Assert.Contains(
                result.Warnings,
                warning => warning.Contains(
                    "CycleTime",
                    StringComparison.Ordinal));
            Assert.Equal(
                "250",
                configService.GetString("PublicVar.CycleTime", "250"));
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    [Fact]
    public void InvalidLegacyXml_FailsWithoutWritingNewConfig()
    {
        var testDirectory = CreateTestDirectory();
        var configDirectory = Path.Combine(testDirectory, "Config");
        var legacyConfigDirectory = Path.Combine(testDirectory, "Legacy");

        try
        {
            CopyDirectory(GetLegacyConfigRoot(), legacyConfigDirectory);
            File.WriteAllText(
                Path.Combine(
                    legacyConfigDirectory,
                    "MesParam",
                    "MesParam.xml"),
                "<MesParam><FactoryNo>10011</MesParam>",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var logService = new TestLogService();
            var configService = new ConfigService(
                logService,
                configDirectory);
            var result = LegacyConfigImporter.Import(
                legacyConfigDirectory,
                configService,
                logService);

            Assert.False(result.Succeeded);
            Assert.Contains(
                result.Errors,
                error => error.Contains(
                    "XML 非法",
                    StringComparison.Ordinal)
                    && error.Contains(
                        "MesParam.xml",
                        StringComparison.Ordinal));
            Assert.False(File.Exists(
                Path.Combine(configDirectory, "settings.json")));
            Assert.Contains(
                logService.Errors,
                error => error.Contains(
                    "MesParam.xml",
                    StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    [Fact]
    public void ImportsCp936PlcConfiguration()
    {
        var testDirectory = CreateTestDirectory();
        var configDirectory = Path.Combine(testDirectory, "Config");
        var legacyConfigDirectory = Path.Combine(testDirectory, "Legacy");

        try
        {
            CopyDirectory(GetLegacyConfigRoot(), legacyConfigDirectory);
            var plcPath = Path.Combine(
                legacyConfigDirectory,
                "PLC",
                "PLCCom.ini");
            var plcText = File.ReadAllText(plcPath, Encoding.UTF8);
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            File.WriteAllText(
                plcPath,
                plcText,
                Encoding.GetEncoding(936));

            var logService = new TestLogService();
            var configService = new ConfigService(
                logService,
                configDirectory);
            var result = LegacyConfigImporter.Import(
                legacyConfigDirectory,
                configService,
                logService);

            Assert.True(
                result.Succeeded,
                string.Join(Environment.NewLine, result.Errors));
            Assert.Equal(
                "192.168.3.100",
                configService.GetString(
                    "PLCCom.PLCInfo_Com_Mes.RemoteIP",
                    ""));
            Assert.Equal(
                string.Empty,
                configService.GetString(
                    "PLCCom.通讯测试端口.RemoteIP",
                    string.Empty));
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

    private static string GetLegacyConfigRoot()
    {
        var configuredRoot = Environment.GetEnvironmentVariable(
            "MES121_S0_CONFIG_ROOT");
        if (!string.IsNullOrWhiteSpace(configuredRoot)
            && Directory.Exists(configuredRoot))
        {
            return configuredRoot;
        }

        return Path.Combine(
            AppContext.BaseDirectory,
            "TestData",
            "LegacyConfigS0");
    }

    private static void CopyDirectory(
        string sourceDirectory,
        string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);
        foreach (var filePath in Directory.GetFiles(
                     sourceDirectory,
                     "*",
                     SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(
                sourceDirectory,
                filePath);
            var destinationPath = Path.Combine(
                destinationDirectory,
                relativePath);
            Directory.CreateDirectory(
                Path.GetDirectoryName(destinationPath)!);
            File.Copy(filePath, destinationPath, overwrite: true);
        }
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

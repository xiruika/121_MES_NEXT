using System.Text.Json.Nodes;
using Mes121.Contracts;
using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class PlcConfigurationServiceTests
{
    [Fact]
    public void Load_ValidConfiguration_ReturnsValidatedOptions()
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration();
        var json = PlcConfigurationJson.Serialize(configuration);
        var context = new FakePluginContext(json);
        var service = new PlcConfigurationService(context);

        var loaded = service.Load();
        var signalPort =
            Assert.IsType<PlcSignalPortOptions>(
                loaded.SignalPort);
        var mesPort =
            Assert.IsType<PlcMesPortOptions>(loaded.MesPort);

        Assert.True(loaded.IsEnabled);
        Assert.Equal(18, signalPort.ScanSignals.Count);
        Assert.Equal(8, signalPort.CompInstalls.Count);
        Assert.Equal(6, mesPort.ReadMDatas.Count);
        Assert.Equal("Com_Signal", signalPort.PortOptions.Name);
        Assert.Equal("Com_Mes", mesPort.PortOptions.Name);
        Assert.Equal(
            PlcConfigurationService.ConfigurationKey,
            context.LastReadKey);
        Assert.Equal(0, context.SaveCount);
    }

    [Fact]
    public void Load_InvalidJson_ThrowsWithLineInformation()
    {
        var context = new FakePluginContext("{ \"IsEnabled\": tru");
        var service = new PlcConfigurationService(context);

        var exception = Assert.Throws<PlcConfigurationLoadException>(
            service.Load);

        Assert.Contains("JSON 格式错误", exception.Message);
        Assert.Contains("第 1 行", exception.Message);
    }

    [Fact]
    public void Load_MissingConfiguration_ThrowsExplicitKeyError()
    {
        var context = new FakePluginContext(null);
        var service = new PlcConfigurationService(context);

        var exception = Assert.Throws<PlcConfigurationLoadException>(
            service.Load);

        Assert.Contains(
            PlcConfigurationService.ConfigurationKey,
            exception.Message);
        Assert.Contains("不存在或为空", exception.Message);
    }

    [Fact]
    public void Load_MissingConnectionField_ReportsExactPath()
    {
        var json = CreateValidJson();
        var root = JsonNode.Parse(json)!.AsObject();
        var connection = root["SignalPort"]!
            ["PortOptions"]!
            ["Connection"]!
            .AsObject();
        connection.Remove("RemoteIp");

        var exception = Assert.Throws<PlcConfigurationLoadException>(
            () => CreateService(root.ToJsonString()).Load());

        Assert.Contains(
            "$.SignalPort.PortOptions.Connection.RemoteIp",
            exception.Message);
        Assert.Contains("缺少必需字段", exception.Message);
    }

    [Fact]
    public void Load_MissingRequiredAddress_ReportsUnitAndField()
    {
        var json = CreateValidJson();
        var root = JsonNode.Parse(json)!.AsObject();
        var readMData = root["MesPort"]!
            ["ReadMDatas"]!
            .AsArray()[0]!
            .AsObject();
        readMData.Remove("Addr_ReadStrData");

        var exception = Assert.Throws<PlcConfigurationLoadException>(
            () => CreateService(root.ToJsonString()).Load());

        Assert.Contains(
            "$.MesPort.ReadMDatas[0].Addr_ReadStrData",
            exception.Message);
        Assert.Contains("必需地址缺失或为空", exception.Message);
    }

    [Fact]
    public void Load_DuplicateKey_ReportsBothConflictPath()
    {
        var json = CreateValidJson();
        var root = JsonNode.Parse(json)!.AsObject();
        var scans = root["SignalPort"]!["ScanSignals"]!.AsArray();
        var firstKey = scans[0]!["Key"]!.GetValue<string>();
        scans[1]!["Key"] = firstKey;

        var exception = Assert.Throws<PlcConfigurationLoadException>(
            () => CreateService(root.ToJsonString()).Load());

        Assert.Contains(
            "$.SignalPort.ScanSignals[1].Key",
            exception.Message);
        Assert.Contains("重复", exception.Message);
    }

    [Fact]
    public void Load_IncorrectS0Counts_ReportsRequiredCounts()
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration();
        var signalPort =
            Assert.IsType<PlcSignalPortOptions>(
                configuration.SignalPort);
        var mesPort =
            Assert.IsType<PlcMesPortOptions>(configuration.MesPort);
        signalPort.ScanSignals.RemoveAt(0);
        signalPort.CompInstalls.RemoveAt(0);
        mesPort.ReadMDatas.RemoveAt(0);
        var json = PlcConfigurationJson.Serialize(configuration);

        var exception = Assert.Throws<PlcConfigurationLoadException>(
            () => CreateService(json).Load());

        Assert.Contains(
            "$.SignalPort.ScanSignals：S0 要求 18",
            exception.Message);
        Assert.Contains(
            "$.SignalPort.CompInstalls：S0 要求 8",
            exception.Message);
        Assert.Contains(
            "$.MesPort.ReadMDatas：S0 要求 6",
            exception.Message);
    }

    [Fact]
    public async Task Load_HeartbeatDisabled_RuntimeExcludesHeartbeatUnit()
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration(
                heartbeatEnabled: false);
        var json = PlcConfigurationJson.Serialize(configuration);

        var loaded = CreateService(json).Load();
        var clientFactory = new FakePlcClientFactory();
        await using var portManager =
            new PlcRuntimeFactory(
                    clientFactory,
                    new RecordingLogService())
                .Create(loaded);
        var signalPort =
            Assert.IsType<PlcSignalPortOptions>(
                loaded.SignalPort);
        var units = portManager
            .GetPort(signalPort.PortOptions.Name)
            .CommunicationUnits;

        Assert.False(signalPort.HeartBeat.IsEnabled);
        Assert.DoesNotContain(
            units,
            unit => unit is ComUnit_HeartBeat);
    }

    [Fact]
    public void Load_RepeatedRead_ReturnsConsistentConfiguration()
    {
        var json = CreateValidJson();
        var service = CreateService(json);

        var first = service.Load();
        var second = service.Load();

        Assert.Equal(
            PlcConfigurationJson.Serialize(first),
            PlcConfigurationJson.Serialize(second));
    }

    [Fact]
    public void Load_InvalidAddressMetadata_ReportsSpecificField()
    {
        var json = CreateValidJson();
        var root = JsonNode.Parse(json)!.AsObject();
        var address = root["SignalPort"]!
            ["ScanSignals"]!
            .AsArray()[0]!
            ["Address_Acq"]!
            .AsObject();
        address["LabelLength"] = 0;
        Assert.Equal(
            0,
            address["LabelLength"]!.GetValue<int>());

        var exception = Assert.Throws<PlcConfigurationLoadException>(
            () => CreateService(root.ToJsonString()).Load());

        Assert.Contains(
            "$.SignalPort.ScanSignals[0].Address_Acq.LabelLength",
            exception.Message);
        Assert.Contains("必须大于 0", exception.Message);
    }

    [Fact]
    public void Load_ConflictingAddressLabel_ReportsBothPaths()
    {
        var json = CreateValidJson();
        var root = JsonNode.Parse(json)!.AsObject();
        var firstTrigger = root["MesPort"]!
            ["ReadMDatas"]!
            .AsArray()[0]!
            ["Addr_TriggerReadData"]!
            .AsObject();
        var duplicateLabel = firstTrigger["AddrLabel"]!
            .GetValue<string>();
        var secondTrigger = root["MesPort"]!
            ["ReadMDatas"]!
            .AsArray()[1]!
            ["Addr_TriggerReadData"]!
            .AsObject();
        secondTrigger["AddrLabel"] = duplicateLabel;
        secondTrigger["LabelList"]![0]![0] = duplicateLabel;

        var exception = Assert.Throws<PlcConfigurationLoadException>(
            () => CreateService(root.ToJsonString()).Load());

        Assert.Contains(
            "$.MesPort.ReadMDatas[1].Addr_TriggerReadData",
            exception.Message);
        Assert.Contains("冲突", exception.Message);
    }

    [Fact]
    public void Load_DisabledPluginWithoutPorts_ReturnsDisabledOptions()
    {
        var json = PlcConfigurationJson.Serialize(
            new PlcPluginOptions
            {
                IsEnabled = false
            });

        var loaded = CreateService(json).Load();

        Assert.False(loaded.IsEnabled);
        Assert.Null(loaded.SignalPort);
        Assert.Null(loaded.MesPort);
    }

    private static string CreateValidJson()
        => PlcConfigurationJson.Serialize(
            PlcPluginConfigurationTests.CreateFullConfiguration());

    private static PlcConfigurationService CreateService(string json)
        => new(new FakePluginContext(json));

    private sealed class FakePluginContext : IPluginContext
    {
        private readonly string? _json;

        internal FakePluginContext(string? json)
        {
            _json = json;
        }

        internal string? LastReadKey { get; private set; }

        internal int SaveCount { get; private set; }

        public void LogInfo(string message)
        {
        }

        public void LogError(
            string message,
            Exception? exception = null)
        {
        }

        public string? GetConfig(string key)
        {
            LastReadKey = key;
            return _json;
        }

        public void SaveConfig(string key, string value)
        {
            SaveCount++;
        }
    }
}

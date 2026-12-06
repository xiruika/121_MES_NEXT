using System.Text.Json.Nodes;
using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class PlcCommunicationUnitEnableTests
{
    [Fact]
    public async Task RuntimeAssembly_DisabledUnits_AreNotCreated()
    {
        var configuration = CreateConfigurationWithAllUnitsDisabled();
        var clientFactory = new FakePlcClientFactory();
        await using var portManager =
            new PlcRuntimeFactory(
                    clientFactory,
                    new RecordingLogService(),
                    new ManualTimeProvider())
                .Create(configuration);
        var signalPort = portManager.GetPort(
            configuration.SignalPort!.PortOptions.Name);
        var mesPort = portManager.GetPort(
            configuration.MesPort!.PortOptions.Name);

        Assert.Equal(2, portManager.GetStates().Count);
        Assert.Empty(signalPort.CommunicationUnits);
        Assert.Empty(mesPort.CommunicationUnits);
        Assert.Equal(2, clientFactory.CreatedClients.Count);
    }

    [Fact]
    public async Task RuntimeAssembly_EnabledUnits_PreserveConfiguredOrder()
    {
        var configuration = CreateConfigurationWithSelectedUnitsDisabled();
        var clientFactory = new FakePlcClientFactory();
        await using var portManager =
            new PlcRuntimeFactory(
                    clientFactory,
                    new RecordingLogService(),
                    new ManualTimeProvider())
                .Create(configuration);
        var signalUnits = portManager
            .GetPort(configuration.SignalPort!.PortOptions.Name)
            .CommunicationUnits;
        var mesUnits = portManager
            .GetPort(configuration.MesPort!.PortOptions.Name)
            .CommunicationUnits;

        Assert.Equal(
            CreateExpectedEnabledSignalUnitTypes(),
            signalUnits.Select(unit => unit.GetType()));
        Assert.Equal(
            CreateExpectedEnabledMesUnitTypes(),
            mesUnits.Select(unit => unit.GetType()));
        Assert.DoesNotContain(
            signalUnits,
            unit => unit is ComUnit_HeartBeat);
        Assert.Equal(
            27,
            signalUnits.Count);
        Assert.Equal(
            7,
            mesUnits.Count);
        var allKeys = signalUnits
            .Concat(mesUnits)
            .Select(unit => unit.Key)
            .ToArray();
        Assert.Equal(
            allKeys.Length,
            allKeys.Distinct(StringComparer.Ordinal).Count());
    }

    private static PlcPluginOptions
        CreateConfigurationWithAllUnitsDisabled()
    {
        var root = CreateConfigurationRoot();
        var signal = root["SignalPort"]!.AsObject();
        var mes = root["MesPort"]!.AsObject();

        SetEnabled(signal["HeartBeat"]!.AsObject(), false);
        SetEnabled(signal["AcqSignal"]!.AsObject(), false);
        SetEnabled(signal["LimitVerify"]!.AsObject(), false);
        SetEnabled(signal["ObtainProcPar"]!.AsObject(), false);
        SetArrayUnitsEnabled(signal["ScanSignals"]!.AsArray(), false);
        SetArrayUnitsEnabled(signal["CompInstalls"]!.AsArray(), false);
        SetArrayUnitsEnabled(mes["ReadMDatas"]!.AsArray(), false);
        SetEnabled(mes["CodeReplace"]!.AsObject(), false);
        SetEnabled(mes["EquipState"]!.AsObject(), false);
        return Deserialize(root);
    }

    private static PlcPluginOptions
        CreateConfigurationWithSelectedUnitsDisabled()
    {
        var root = CreateConfigurationRoot();
        var signal = root["SignalPort"]!.AsObject();
        var mes = root["MesPort"]!.AsObject();

        SetEnabled(signal["HeartBeat"]!.AsObject(), false);
        SetEnabled(
            signal["ScanSignals"]!.AsArray()[2]!.AsObject(),
            false);
        SetEnabled(
            signal["CompInstalls"]!.AsArray()[5]!.AsObject(),
            false);
        SetEnabled(
            mes["ReadMDatas"]!.AsArray()[1]!.AsObject(),
            false);
        return Deserialize(root);
    }

    private static JsonObject CreateConfigurationRoot()
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration();
        return JsonNode.Parse(
                PlcConfigurationJson.Serialize(configuration))!
            .AsObject();
    }

    private static void SetArrayUnitsEnabled(
        JsonArray units,
        bool enabled)
    {
        foreach (var unit in units)
        {
            SetEnabled(unit!.AsObject(), enabled);
        }
    }

    private static void SetEnabled(
        JsonObject unit,
        bool enabled)
    {
        unit["IsEnabled"] = enabled;
    }

    private static PlcPluginOptions Deserialize(
        JsonObject root)
        => PlcConfigurationJson.Deserialize(
            root.ToJsonString());

    private static Type[] CreateExpectedEnabledSignalUnitTypes()
    {
        var unitTypes = new List<Type>
        {
            typeof(ComUnit_AcqSignal)
        };
        for (var index = 0; index < 18; index++)
        {
            if (index != 2)
            {
                unitTypes.Add(typeof(ComUnit_ScanSignal));
            }
        }

        unitTypes.Add(typeof(ComUnit_LimitVerify));
        for (var index = 0; index < 8; index++)
        {
            if (index != 5)
            {
                unitTypes.Add(typeof(ComUnit_CompInstall));
            }
        }

        unitTypes.Add(typeof(ComUnit_ObtainProcPar));
        return unitTypes.ToArray();
    }

    private static Type[] CreateExpectedEnabledMesUnitTypes()
    {
        var unitTypes = new List<Type>();
        for (var index = 0; index < 6; index++)
        {
            if (index != 1)
            {
                unitTypes.Add(typeof(ComUnit_ReadMData));
            }
        }

        unitTypes.Add(typeof(ComUnit_CodeReplace));
        unitTypes.Add(typeof(ComUnit_EquipState));
        return unitTypes.ToArray();
    }
}

using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class PlcRuntimeFactoryTests
{
    [Fact]
    public async Task Create_AssemblesSignalAndMesPortsWithDistinctClients()
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration();
        var clientFactory = new FakePlcClientFactory();
        var logService = new RecordingLogService();
        await using var portManager =
            new PlcRuntimeFactory(
                    clientFactory,
                    logService)
                .Create(configuration);

        var signalOptions = configuration.SignalPort!;
        var mesOptions = configuration.MesPort!;
        var signalPort = portManager.GetPort(
            signalOptions.PortOptions.Name);
        var mesPort = portManager.GetPort(
            mesOptions.PortOptions.Name);

        Assert.Equal(2, portManager.GetStates().Count);
        Assert.Equal(PlcPortKind.Signal, signalPort.Kind);
        Assert.Equal(PlcPortKind.Mes, mesPort.Kind);
        Assert.Equal(2, clientFactory.CreatedClients.Count);
        Assert.NotSame(
            clientFactory.CreatedClients[0],
            clientFactory.CreatedClients[1]);
    }

    [Fact]
    public async Task Create_DefaultConfiguration_HasExpectedCountsAndOrder()
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration();
        var clientFactory = new FakePlcClientFactory();
        var logService = new RecordingLogService();
        await using var portManager =
            new PlcRuntimeFactory(
                    clientFactory,
                    logService)
                .Create(configuration);

        var signalPort = portManager.GetPort(
            configuration.SignalPort!.PortOptions.Name);
        var mesPort = portManager.GetPort(
            configuration.MesPort!.PortOptions.Name);

        Assert.Equal(30, signalPort.CommunicationUnits.Count);
        Assert.Equal(8, mesPort.CommunicationUnits.Count);
        Assert.Equal(
            CreateExpectedSignalUnitTypes(),
            signalPort.CommunicationUnits
                .Select(unit => unit.GetType())
                .ToArray());
        Assert.Equal(
            CreateExpectedMesUnitTypes(),
            mesPort.CommunicationUnits
                .Select(unit => unit.GetType())
                .ToArray());
    }

    [Fact]
    public async Task Create_DefaultConfiguration_HasUniqueGroupAndGlobalKeys()
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration();
        var clientFactory = new FakePlcClientFactory();
        var logService = new RecordingLogService();
        await using var portManager =
            new PlcRuntimeFactory(
                    clientFactory,
                    logService)
                .Create(configuration);
        var signalUnits = portManager
            .GetPort(configuration.SignalPort!.PortOptions.Name)
            .CommunicationUnits;
        var mesUnits = portManager
            .GetPort(configuration.MesPort!.PortOptions.Name)
            .CommunicationUnits;

        AssertUniqueKeys<ComUnit_ScanSignal>(signalUnits, 18);
        AssertUniqueKeys<ComUnit_CompInstall>(signalUnits, 8);
        AssertUniqueKeys<ComUnit_ReadMData>(mesUnits, 6);

        var allKeys = signalUnits
            .Concat(mesUnits)
            .Select(unit => unit.Key)
            .ToArray();
        Assert.Equal(38, allKeys.Length);
        Assert.Equal(
            allKeys.Length,
            allKeys.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task Create_WhenHeartbeatDisabled_DoesNotRegisterHeartbeat()
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration(
                heartbeatEnabled: false);
        var clientFactory = new FakePlcClientFactory();
        var logService = new RecordingLogService();
        await using var portManager =
            new PlcRuntimeFactory(
                    clientFactory,
                    logService)
                .Create(configuration);
        var signalUnits = portManager
            .GetPort(configuration.SignalPort!.PortOptions.Name)
            .CommunicationUnits;

        Assert.Equal(29, signalUnits.Count);
        Assert.DoesNotContain(
            signalUnits,
            unit => unit is ComUnit_HeartBeat);
        Assert.IsType<ComUnit_AcqSignal>(signalUnits[0]);
    }

    [Fact]
    public void Create_WithEmptyRequiredAddress_RejectsBeforeCreatingClients()
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration();
        var address = configuration
            .SignalPort!
            .AcqSignal
            .Address_Acq!;
        address.AddrLabel = string.Empty;
        var clientFactory = new FakePlcClientFactory();
        var logService = new RecordingLogService();
        var runtimeFactory = new PlcRuntimeFactory(
            clientFactory,
            logService);

        var exception = Assert.Throws<ArgumentException>(
            () => runtimeFactory.Create(configuration));

        Assert.Contains(
            "Address_Acq",
            exception.Message,
            StringComparison.Ordinal);
        Assert.Empty(clientFactory.CreatedClients);
    }

    [Fact]
    public void Create_WithInvalidInstanceCount_RejectsBeforeCreatingClients()
    {
        var configuration =
            PlcPluginConfigurationTests.CreateFullConfiguration();
        configuration.SignalPort!.ScanSignals.RemoveAt(0);
        var clientFactory = new FakePlcClientFactory();
        var logService = new RecordingLogService();
        var runtimeFactory = new PlcRuntimeFactory(
            clientFactory,
            logService);

        var exception = Assert.Throws<ArgumentException>(
            () => runtimeFactory.Create(configuration));

        Assert.Contains(
            "ScanSignals",
            exception.Message,
            StringComparison.Ordinal);
        Assert.Contains(
            "18",
            exception.Message,
            StringComparison.Ordinal);
        Assert.Empty(clientFactory.CreatedClients);
    }

    private static void AssertUniqueKeys<TUnit>(
        IEnumerable<IPlcCommunicationUnit> units,
        int expectedCount)
        where TUnit : IPlcCommunicationUnit
    {
        var selectedUnits = units
            .Where(unit => unit is TUnit)
            .ToArray();
        var keys = selectedUnits
            .Select(unit => unit.Key)
            .ToArray();

        Assert.Equal(expectedCount, selectedUnits.Length);
        Assert.Equal(
            keys.Length,
            keys.Distinct(StringComparer.Ordinal).Count());
    }

    private static Type[] CreateExpectedSignalUnitTypes()
    {
        var unitTypes = new List<Type>
        {
            typeof(ComUnit_HeartBeat),
            typeof(ComUnit_AcqSignal)
        };
        unitTypes.AddRange(
            Enumerable.Repeat(
                typeof(ComUnit_ScanSignal),
                18));
        unitTypes.Add(typeof(ComUnit_LimitVerify));
        unitTypes.AddRange(
            Enumerable.Repeat(
                typeof(ComUnit_CompInstall),
                8));
        unitTypes.Add(typeof(ComUnit_ObtainProcPar));
        return unitTypes.ToArray();
    }

    private static Type[] CreateExpectedMesUnitTypes()
    {
        var unitTypes = Enumerable
            .Repeat(typeof(ComUnit_ReadMData), 6)
            .ToList();
        unitTypes.Add(typeof(ComUnit_CodeReplace));
        unitTypes.Add(typeof(ComUnit_EquipState));
        return unitTypes.ToArray();
    }
}

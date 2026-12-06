using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ThirdBatchCommunicationUnitPollingTests
{
    [Fact]
    public async Task Polling_ExecutesThenWritesThirdBatchInQueueOrder()
    {
        var snapshot =
            LegacyPlcConfigurationSnapshot.CompInstallInstances[0];
        var compOptions = CreateCompInstallOptions(snapshot);
        var obtainAddress = LegacyPlcConfigurationSnapshot
            .CreateObtainProcParAddress();
        var client = new LegacyPlcSimulator();
        client.SetReadValue(compOptions.Address_Acq!, 0);
        client.SetReadValue(compOptions.Address_Install!, 0);
        client.SetReadValue(compOptions.Address_Removal!, 0);
        var timeProvider = new ManualTimeProvider();
        await using var manager = new PlcPortManager(
            new FixedPlcClientFactory(client),
            new RecordingLogService(),
            timeProvider);
        ComUnit_CompInstall? compUnit = null;
        ComUnit_ObtainProcPar? obtainUnit = null;
        var port = manager.RegisterPort(
            CreateOptions(),
            portClient =>
            {
                compUnit = new ComUnit_CompInstall(
                    portClient,
                    compOptions,
                    timeProvider);
                obtainUnit = new ComUnit_ObtainProcPar(
                    portClient,
                    new ComUnit_ObtainProcParOptions
                    {
                        Key = "batch3.obtain",
                        Address_ObtainPar = obtainAddress
                    });
                return [compUnit, obtainUnit];
            });

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        port.QueueWrite(
            compUnit!,
            "2",
            ["100", "90", "10", "CODE"]);
        port.QueueWrite(
            obtainUnit!,
            string.Empty,
            ["39", "38", "30000", "14100", "30000", "14200", "30000"]);

        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Equal(
            [
                $"read:{snapshot.Address_Acq}",
                $"read:{snapshot.Address_Install}",
                $"read:{snapshot.Address_Removal}",
                $"write:{snapshot.Address_InstallResult}=2",
                $"write:{obtainAddress.AddrLabel}=39,38,30000,14100,30000,14200,30000"
            ],
            client.Operations);
    }

    private static ComUnit_CompInstallOptions CreateCompInstallOptions(
        LegacyCompInstallSnapshot snapshot)
        => new()
        {
            Key = "batch3.compInstall",
            Name = snapshot.Name,
            Address_Acq =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_Acq),
            Address_Install =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_Install),
            Address_ComponentCode =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_ComponentCode),
            Address_Removal =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_Removal),
            Address_RemovalCode =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_RemovalCode),
            Address_RemovalState =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_RemovalState),
            Address_RemovalQty =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_RemovalQty),
            DeviceID = snapshot.DeviceID,
            ScanType = snapshot.ScanType,
            CodeLength =
                LegacyPlcConfigurationSnapshot.CompInstallCodeLength,
            FoolProofTime =
                LegacyPlcConfigurationSnapshot
                    .CompInstallFoolProofTime,
            IsSendInstallResult = true,
            Address_InstallResult =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_InstallResult),
            IsSendCode = true,
            Address_Data =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_Data),
            IsSendQty = true,
            Address_MaxQty =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_MaxQty),
            Address_AlertQty =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_AlertQty),
            Address_UsedQty =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_UsedQty),
            IsSendRemovalResult = true,
            Address_RemovalResult =
                LegacyPlcConfigurationSnapshot.CreateAddress(
                    snapshot.Address_RemovalResult),
            UploadToolUsageTimeSpan =
                LegacyPlcConfigurationSnapshot
                    .UploadToolUsageTimeSpan
        };

    private static PlcPortOptions CreateOptions()
        => new()
        {
            Name = "ThirdBatchPort",
            Kind = PlcPortKind.Signal,
            Connection = new PlcConnectionSettings
            {
                PlcType = PlcProtocol.OmronEip,
                RemoteIp = "192.168.3.100",
                RemotePort = 44818,
                LocalIp = "192.168.3.161",
                LocalPort = 8000,
                PingNum = 3,
                PingTimeout = 3000
            },
            PollInterval = PlcLegacyTiming.DefaultPollInterval
        };

    private sealed class FixedPlcClientFactory : IPlcClientFactory
    {
        private readonly IPlcClient _client;

        public FixedPlcClientFactory(IPlcClient client)
        {
            _client = client;
        }

        public IPlcClient Create(
            string portName,
            PlcConnectionSettings settings)
            => _client;
    }
}

using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class SecondBatchCommunicationUnitPollingTests
{
    [Fact]
    public async Task Polling_ExecutesSecondBatchInRegistrationOrder()
    {
        var verify = SimulatedAddress.Create("batch2.limit.verify");
        var logout = SimulatedAddress.Create("batch2.limit.logout");
        var userId = SimulatedAddress.Create("batch2.limit.user");
        var equipState = SimulatedAddress.Create("batch2.equip.state");
        var trigger = SimulatedAddress.Create("batch2.mdata.trigger");
        var intAddress = SimulatedAddress.Create("batch2.mdata.int");
        var stringAddress = SimulatedAddress.Create("batch2.mdata.string");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(verify, 1);
        client.SetReadValue(logout, 0);
        client.SetReadValue(userId, "OP");
        client.SetReadValue(equipState, 2);
        client.SetReadValue(trigger, 1);
        client.SetReadValue(intAddress, 9);
        client.SetReadValue(stringAddress, "raw");
        var timeProvider = new ManualTimeProvider();
        await using var manager = new PlcPortManager(
            new FixedPlcClientFactory(client),
            new RecordingLogService(),
            timeProvider);
        ComUnit_LimitVerify? limitUnit = null;
        ComUnit_EquipState? equipUnit = null;
        ComUnit_ReadMData? readUnit = null;
        var port = manager.RegisterPort(
            CreateOptions(),
            portClient =>
            {
                Assert.Same(client, portClient);
                limitUnit = new ComUnit_LimitVerify(
                    portClient,
                    new ComUnit_LimitVerifyOptions
                    {
                        Key = "batch2.limit",
                        Address_Verify = verify,
                        Address_Logout = logout,
                        Address_UserID = userId,
                        ID_MaxLength = 20
                    },
                    timeProvider);
                equipUnit = new ComUnit_EquipState(
                    portClient,
                    new ComUnit_EquipStateOptions
                    {
                        Key = "batch2.equip",
                        Addr_EquipState = equipState
                    },
                    timeProvider);
                readUnit = new ComUnit_ReadMData(
                    portClient,
                    new ComUnit_ReadMDataOptions
                    {
                        Key = "batch2.mdata",
                        Addr_TriggerReadData = trigger,
                        Addr_ReadIntData = intAddress,
                        Addr_ReadStrData = stringAddress,
                        DataType = EMDataType.Coil,
                        MachineNo = "MES"
                    },
                    timeProvider);
                return [limitUnit, equipUnit, readUnit];
            });
        var verifyRequests = 0;
        var stateChanges = 0;
        var dataReceived = 0;
        limitUnit!.VerifyRequested += _ => verifyRequests++;
        equipUnit!.EquipStateChanged += _ => stateChanges++;
        readUnit!.MDataReceived += _ => dataReceived++;

        Assert.True(await port.ConnectAsync(CancellationToken.None));
        await port.ProcessCycleAsync(CancellationToken.None);

        Assert.Equal(1, verifyRequests);
        Assert.Equal(1, stateChanges);
        Assert.Equal(1, dataReceived);
        Assert.Equal(
            [
                "read:batch2.limit.verify",
                "write:batch2.limit.verify=0",
                "read:batch2.limit.user",
                "read:batch2.limit.logout",
                "read:batch2.equip.state",
                "read:batch2.mdata.trigger",
                "read:batch2.mdata.int",
                "read:batch2.mdata.string",
                "write:batch2.mdata.trigger=2"
            ],
            client.Operations);
    }

    private static PlcPortOptions CreateOptions()
        => new()
        {
            Name = "SecondBatchPort",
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

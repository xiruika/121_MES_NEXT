using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ComUnitLimitVerifyTests
{
    [Fact]
    public async Task Execute_ValidAccountRequestsVerifyAfterResetAndUserIdRead()
    {
        var verify = SimulatedAddress.Create("limit.verify");
        var logout = SimulatedAddress.Create("limit.logout");
        var userId = SimulatedAddress.Create("limit.userId");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(verify, 1);
        client.SetReadValue(logout, 0);
        client.SetReadValue(userId, "OP-001");
        var timeProvider = new ManualTimeProvider();
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_Verify = verify,
                Address_Logout = logout,
                Address_UserID = userId,
                ID_MaxLength = 20
            },
            timeProvider);
        var received = new List<LimitVerifyRequestedData>();
        var logoutRequests = 0;
        unit.VerifyRequested += received.Add;
        unit.LogoutRequested += _ => logoutRequests++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                "read:limit.verify",
                "write:limit.verify=0",
                "read:limit.userId",
                "read:limit.logout"
            ],
            client.Operations);
        var request = Assert.Single(received);
        Assert.Equal("OP-001", request.Account);
        Assert.Equal(timeProvider.GetUtcNow(), request.Time);
        Assert.Equal(0, logoutRequests);
    }

    [Fact]
    public async Task Execute_OverlongAccountWritesLegacyCodeThreeWithoutRequest()
    {
        var verify = SimulatedAddress.Create("limit.long.verify");
        var logout = SimulatedAddress.Create("limit.long.logout");
        var userId = SimulatedAddress.Create("limit.long.userId");
        var result = SimulatedAddress.Create("limit.long.result");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(verify, 1);
        client.SetReadValue(logout, 0);
        client.SetReadValue(userId, "ACCOUNT-TOO-LONG");
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_Verify = verify,
                Address_Logout = logout,
                Address_UserID = userId,
                Address_Result = result,
                ID_MaxLength = 5,
                IsSendResult = false
            });
        var received = 0;
        unit.VerifyRequested += _ => received++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                "read:limit.long.verify",
                "write:limit.long.verify=0",
                "read:limit.long.userId",
                "write:limit.long.result=3",
                "read:limit.long.logout"
            ],
            client.Operations);
        Assert.Equal(0, received);
        Assert.Equal(["3"], client.GetValue(result));
    }

    [Fact]
    public async Task Execute_UserIdReadFailureDoesNotRequestVerify()
    {
        var verify = SimulatedAddress.Create("limit.failure.verify");
        var logout = SimulatedAddress.Create("limit.failure.logout");
        var userId = SimulatedAddress.Create("limit.failure.userId");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(verify, 1);
        client.SetReadValue(logout, 0);
        client.FailRead(userId);
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_Verify = verify,
                Address_Logout = logout,
                Address_UserID = userId,
                ID_MaxLength = 20
            });
        var received = 0;
        unit.VerifyRequested += _ => received++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                "read:limit.failure.verify",
                "write:limit.failure.verify=0",
                "read:limit.failure.userId",
                "read:limit.failure.logout"
            ],
            client.Operations);
        Assert.Equal(0, received);
    }

    [Fact]
    public async Task Execute_EmptyUserIdAddressResetsThenReturnsFalse()
    {
        var verify = SimulatedAddress.Create("limit.empty.verify");
        var logout = SimulatedAddress.Create("limit.empty.logout");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(verify, 1);
        client.SetReadValue(logout, 0);
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_Verify = verify,
                Address_Logout = logout,
                Address_UserID = null
            });

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                "read:limit.empty.verify",
                "write:limit.empty.verify=0",
                "read:limit.empty.logout"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Execute_LogoutResetsThenWritesLegacyLogoutValuesInOrder()
    {
        var verify = SimulatedAddress.Create("limit.logout.verify");
        var logout = SimulatedAddress.Create("limit.logout.trigger");
        var limit = SimulatedAddress.Create("limit.logout.limit");
        var userName = SimulatedAddress.Create("limit.logout.name");
        var result = SimulatedAddress.Create("limit.logout.result");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(verify, 0);
        client.SetReadValue(logout, 1);
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_Verify = verify,
                Address_Logout = logout,
                Address_Limit = limit,
                Address_UserName = userName,
                Address_Result = result,
                IsSendLimit = true,
                IsSendUserName = true,
                IsSendResult = true
            });
        var logoutRequested = 0;
        unit.LogoutRequested += _ => logoutRequested++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                "read:limit.logout.verify",
                "read:limit.logout.trigger",
                "write:limit.logout.trigger=0",
                "write:limit.logout.limit=-1",
                "write:limit.logout.name=未登录",
                "write:limit.logout.result=1"
            ],
            client.Operations);
        Assert.Equal(1, logoutRequested);
    }

    [Fact]
    public async Task Execute_LogoutResetFailureKeepsLegacyReadSuccessReturnValue()
    {
        var verify = SimulatedAddress.Create("limit.reset.verify");
        var logout = SimulatedAddress.Create("limit.reset.logout");
        var userName = SimulatedAddress.Create("limit.reset.name");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(verify, 0);
        client.SetReadValue(logout, 1);
        client.FailWrite(logout);
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_Verify = verify,
                Address_Logout = logout,
                Address_UserName = userName,
                IsSendUserName = true
            });
        var logoutRequested = 0;
        unit.LogoutRequested += _ => logoutRequested++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                "read:limit.reset.verify",
                "read:limit.reset.logout",
                "write:limit.reset.logout=0"
            ],
            client.Operations);
        Assert.Equal(0, logoutRequested);
    }

    [Fact]
    public async Task Execute_RepeatedTriggersAreNotDeduplicated()
    {
        var verify = SimulatedAddress.Create("limit.repeat.verify");
        var logout = SimulatedAddress.Create("limit.repeat.logout");
        var userId = SimulatedAddress.Create("limit.repeat.userId");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(logout, 0);
        client.SetReadValue(userId, "OP");
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_Verify = verify,
                Address_Logout = logout,
                Address_UserID = userId,
                ID_MaxLength = 20
            });
        var received = new List<string>();
        unit.VerifyRequested += data => received.Add(data.Account);

        client.SetReadValue(verify, 1);
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        client.SetReadValue(verify, 1);
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(["OP", "OP"], received);
        Assert.Equal(
            [
                "read:limit.repeat.verify",
                "write:limit.repeat.verify=0",
                "read:limit.repeat.userId",
                "read:limit.repeat.logout",
                "read:limit.repeat.verify",
                "write:limit.repeat.verify=0",
                "read:limit.repeat.userId",
                "read:limit.repeat.logout"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Execute_NonIntegerTriggerDoesNotResetOrRequest()
    {
        var verify = SimulatedAddress.Create("limit.type.verify");
        var logout = SimulatedAddress.Create("limit.type.logout");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(verify, "1");
        client.SetReadValue(logout, 0);
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_Verify = verify,
                Address_Logout = logout
            });
        var received = 0;
        unit.VerifyRequested += _ => received++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            ["read:limit.type.verify", "read:limit.type.logout"],
            client.Operations);
        Assert.Equal(0, received);
    }

    [Fact]
    public async Task Execute_CommunicationExceptionMarksUnitFaulted()
    {
        var verify = SimulatedAddress.Create("limit.exception.verify");
        var client = new FakePlcClient
        {
            ReadHandler = (_, _) =>
                throw new InvalidOperationException("PLC read failed")
        };
        var unit = new ComUnit_LimitVerify(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_Verify = verify,
                Address_Logout =
                    SimulatedAddress.Create("limit.exception.logout")
            });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => unit.ExecuteAsync(CancellationToken.None).AsTask());

        Assert.Equal("PLC read failed", exception.Message);
        Assert.Equal(ComUnitRuntimeState.Faulted, unit.State);
        Assert.Equal(ComUnitOperation.Execute, unit.LastError?.Operation);
    }

    [Fact]
    public async Task Execute_EmptyTriggerAddressesReturnFalseWithoutIo()
    {
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions());

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    [Fact]
    public async Task Execute_EmptyVerifyAddressLabelSkipsVerifyButProcessesLogout()
    {
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_Verify = new PLC.AddrInfo
                {
                    AddrLabel = string.Empty
                },
                Address_Logout =
                    SimulatedAddress.Create("limit.empty.logout")
            });

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(
            ["read:limit.empty.logout"],
            client.Operations);
    }

    [Fact]
    public async Task Write_SuccessWritesLimitUserThenResult()
    {
        var limit = SimulatedAddress.Create("limit.write.limit");
        var userName = SimulatedAddress.Create("limit.write.name");
        var result = SimulatedAddress.Create("limit.write.result");
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_Limit = limit,
                Address_UserName = userName,
                Address_Result = result,
                IsSendLimit = true,
                IsSendUserName = true,
                IsSendResult = true
            });

        Assert.True(
            await unit.WriteAsync(
                "1",
                ["E", "OP-002"],
                CancellationToken.None));

        Assert.Equal(
            [
                "write:limit.write.limit=E",
                "write:limit.write.name=OP-002",
                "write:limit.write.result=1"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Write_UserNameFailureStillWritesOriginalResult()
    {
        var userName = SimulatedAddress.Create("limit.fail.name");
        var result = SimulatedAddress.Create("limit.fail.result");
        var client = new LegacyPlcSimulator();
        client.FailWrite(userName);
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_UserName = userName,
                Address_Result = result,
                IsSendUserName = true,
                IsSendResult = true
            });

        Assert.False(
            await unit.WriteAsync(
                "1",
                ["E", "OP-003"],
                CancellationToken.None));

        Assert.Equal(
            [
                "write:limit.fail.name=OP-003",
                "write:limit.fail.result=1"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Write_FailureResultSkipsPermissionDataAndPreservesTwo()
    {
        var limit = SimulatedAddress.Create("limit.ng.limit");
        var userName = SimulatedAddress.Create("limit.ng.name");
        var result = SimulatedAddress.Create("limit.ng.result");
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_Limit = limit,
                Address_UserName = userName,
                Address_Result = result,
                IsSendLimit = true,
                IsSendUserName = true,
                IsSendResult = true
            });

        Assert.True(
            await unit.WriteAsync(
                "2",
                ["E", "OP-004"],
                CancellationToken.None));

        Assert.Equal(
            ["write:limit.ng.result=2"],
            client.Operations);
    }

    [Fact]
    public void Addresses_PreserveAllLegacyFieldsAndDirections()
    {
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_LimitVerifyOptions
            {
                Address_Verify =
                    SimulatedAddress.Create("limit.field.verify"),
                Address_Logout =
                    SimulatedAddress.Create("limit.field.logout"),
                Address_UserID =
                    SimulatedAddress.Create("limit.field.userId"),
                Address_Result =
                    SimulatedAddress.Create("limit.field.result"),
                Address_Limit =
                    SimulatedAddress.Create("limit.field.limit"),
                Address_UserName =
                    SimulatedAddress.Create("limit.field.userName")
            });

        Assert.Equal(
            [
                "Address_Verify",
                "Address_Logout",
                "Address_UserID",
                "Address_Result",
                "Address_Limit",
                "Address_UserName"
            ],
            unit.Addresses.Select(address => address.Name));
        Assert.Equal(
            [
                ComUnitAddressAccess.ReadWrite,
                ComUnitAddressAccess.ReadWrite,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Write,
                ComUnitAddressAccess.Write,
                ComUnitAddressAccess.Write
            ],
            unit.Addresses.Select(address => address.Access));
        Assert.All(
            unit.Addresses,
            address => Assert.True(address.IsConfigured));
    }

    private static ComUnit_LimitVerify CreateUnit(
        LegacyPlcSimulator client,
        ComUnit_LimitVerifyOptions options,
        TimeProvider? timeProvider = null)
        => new(client, options, timeProvider);
}

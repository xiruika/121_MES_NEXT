using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ComUnitObtainProcParTests
{
    [Fact]
    public void Snapshot_PreservesTenLegacyLabelsInOneAddress()
    {
        var address = LegacyPlcConfigurationSnapshot
            .CreateObtainProcParAddress();
        var client = new LegacyPlcSimulator();
        var unit = new ComUnit_ObtainProcPar(
            client,
            new ComUnit_ObtainProcParOptions
            {
                Key = "obtain.snapshot",
                Name = "设备参数下发",
                Address_ObtainPar = address
            });

        Assert.Equal(
            string.Join(
                ";",
                LegacyPlcConfigurationSnapshot.ObtainProcParLabels),
            address.AddrLabel);
        var labels = Assert.Single(address.LabelList);
        Assert.Equal(
            LegacyPlcConfigurationSnapshot.ObtainProcParLabels,
            labels);
        Assert.Equal(',', address.SplitChar);
        var configuredAddress = Assert.Single(unit.Addresses);
        Assert.Equal("Address_ObtainPar", configuredAddress.Name);
        Assert.Equal(
            ComUnitAddressAccess.Write,
            configuredAddress.Access);
        Assert.True(configuredAddress.IsConfigured);
    }

    [Fact]
    public void ProcessParameters_PreserveLegacyOrderAndScaling()
    {
        var values = new ObtainProcessParameterValues(
            CatTierStd: 39,
            AnoTierStd: 38,
            SepaTensionStd: 3,
            CatFeedLengthStd: 1.41,
            CatCoilTensionStd: 3,
            AnoFeedLengthStd: 1.42,
            AnoCoilTensionStd: 2.5);

        Assert.Equal(
            [
                "39",
                "38",
                "300",
                "141",
                "300",
                "142",
                "250"
            ],
            values.ToLegacyPlcValues());
    }

    [Fact]
    public async Task Write_JoinsValuesWithEnglishCommaAndIgnoresResult()
    {
        var address = LegacyPlcConfigurationSnapshot
            .CreateObtainProcParAddress();
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(client, address);

        Assert.True(
            await unit.WriteAsync(
                "ignored",
                ["1", "2", "3"],
                CancellationToken.None));

        Assert.Equal(
            [$"write:{address.AddrLabel}=1,2,3"],
            client.Operations);
    }

    [Fact]
    public async Task Write_ProcessParameterValuesUsesSameSingleAddressCall()
    {
        var address = LegacyPlcConfigurationSnapshot
            .CreateObtainProcParAddress();
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(client, address);
        var values = new ObtainProcessParameterValues(
            30,
            40,
            2.5,
            1.25,
            3.5,
            1.5,
            4.5);

        Assert.True(
            await unit.WriteAsync(
                values,
                CancellationToken.None));

        Assert.Equal(
            [$"write:{address.AddrLabel}=30,40,250,125,350,150,450"],
            client.Operations);
    }

    [Fact]
    public async Task Write_EmptyDataReturnsFalseWithoutIo()
    {
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            LegacyPlcConfigurationSnapshot
                .CreateObtainProcParAddress());

        Assert.False(
            await unit.WriteAsync(
                string.Empty,
                null,
                CancellationToken.None));
        Assert.False(
            await unit.WriteAsync(
                string.Empty,
                [],
                CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    [Fact]
    public async Task Write_EmptyAddressReturnsFalseWithoutIo()
    {
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new PLC.AddrInfo
            {
                AddrLabel = string.Empty
            });

        Assert.False(
            await unit.WriteAsync(
                string.Empty,
                ["1"],
                CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    [Fact]
    public async Task Write_ClientFailureReturnsFalse()
    {
        var address = LegacyPlcConfigurationSnapshot
            .CreateObtainProcParAddress();
        var client = new LegacyPlcSimulator();
        client.FailWrite(address);
        var unit = CreateUnit(client, address);

        Assert.False(
            await unit.WriteAsync(
                string.Empty,
                ["1", "2"],
                CancellationToken.None));
    }

    [Fact]
    public async Task Write_CommunicationExceptionMarksUnitFaulted()
    {
        var address = LegacyPlcConfigurationSnapshot
            .CreateObtainProcParAddress();
        var client = new FakePlcClient
        {
            WriteHandler = (_, _, _) =>
                throw new InvalidOperationException("PLC write failed")
        };
        var unit = CreateUnit(client, address);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => unit.WriteAsync(
                    string.Empty,
                    ["1"],
                    CancellationToken.None)
                .AsTask());

        Assert.Equal("PLC write failed", exception.Message);
        Assert.Equal(ComUnitRuntimeState.Faulted, unit.State);
        Assert.Equal(ComUnitOperation.Write, unit.LastError?.Operation);
    }

    [Fact]
    public async Task Execute_IsReadOnlyAndDoesNotAccessPlc()
    {
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            LegacyPlcConfigurationSnapshot
                .CreateObtainProcParAddress());

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    private static ComUnit_ObtainProcPar CreateUnit(
        IPlcClient client,
        PLC.AddrInfo address)
        => new(
            client,
            new ComUnit_ObtainProcParOptions
            {
                Key = "obtain.test",
                Name = "设备参数下发",
                Address_ObtainPar = address
            });
}

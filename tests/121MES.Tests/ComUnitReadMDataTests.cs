using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class ComUnitReadMDataTests
{
    [Fact]
    public async Task Execute_ReadsIntThenStringMergesAndResetsWithTwo()
    {
        var trigger = SimulatedAddress.Create("mdata.trigger");
        var intAddress = SimulatedAddress.Create("mdata.int");
        var stringAddress = SimulatedAddress.Create("mdata.string");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(trigger, 1);
        client.SetReadValue(stringAddress, "ignored", "STRING-1");
        client.SetReadValue(intAddress, 7, 8);
        var unit = CreateUnit(
            client,
            new ComUnit_ReadMDataOptions
            {
                Addr_TriggerReadData = trigger,
                Addr_ReadIntData = intAddress,
                Addr_ReadStrData = stringAddress,
                DataType = EMDataType.Coil,
                MachineNo = "MES-MACHINE"
            });
        var received = new List<ReadMDataReceivedData>();
        unit.MDataReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                "read:mdata.trigger",
                "read:mdata.int",
                "read:mdata.string",
                "write:mdata.trigger=2"
            ],
            client.Operations);
        var data = Assert.Single(received);
        Assert.Equal(
            ["MES-MACHINE", "STRING-1", "7", "8"],
            data.Values);
        Assert.IsType<DiecuttingReadData>(data.ConvertedData);
    }

    [Fact]
    public async Task Execute_CoilPreservesLegacyScalingAndConversions()
    {
        var addresses = CreateAddresses("coil");
        var client = new LegacyPlcSimulator();
        var source = CreateCoilValues();
        client.SetReadValue(addresses.Trigger, 1);
        client.SetReadValue(
            addresses.String,
            source.Take(31).Cast<object>().ToArray());
        client.SetReadValue(addresses.Int, int.Parse(source[31]));
        var unit = new ComUnit_ReadMData(
            client,
            CreateOptions(
                addresses,
                EMDataType.Coil,
                "MES-COIL"));
        var received = new List<ReadMDataReceivedData>();
        unit.MDataReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        var converted = Assert.IsType<DiecuttingReadData>(
            Assert.Single(received).ConvertedData);
        Assert.Equal("MES-COIL", converted.EquipID);
        Assert.Equal("OK", converted.PolarityResult);
        Assert.Equal("12.34", converted.CoilTension);
        Assert.Equal("极片接带", converted.DefectResult);
        Assert.Equal("ELECTRODE", converted.ElecID);
        Assert.Equal("正极", converted.Polarity);
    }

    [Fact]
    public async Task Execute_BatteryPreservesLegacyStationScoresAndTiers()
    {
        var addresses = CreateAddresses("battery");
        var client = new LegacyPlcSimulator();
        var source = CreateBatteryValues();
        client.SetReadValue(addresses.Trigger, 1);
        client.SetReadValue(
            addresses.String,
            source.Take(73).Cast<object>().ToArray());
        client.SetReadValue(addresses.Int, int.Parse(source[73]));
        var unit = CreateUnit(
            client,
            CreateOptions(
                addresses,
                EMDataType.Battery,
                "MES-BATTERY"));
        var received = new List<ReadMDataReceivedData>();
        unit.MDataReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        var converted = Assert.IsType<LaminationReadData>(
            Assert.Single(received).ConvertedData);
        Assert.Equal("MES-BATTERY", converted.EquipID);
        Assert.Equal("D", converted.Station);
        Assert.Equal("2#", converted.EquipNumber);
        Assert.Equal("17.00", converted.AnoToCat_LeftUp_L);
        Assert.Equal("18.00", converted.AnoToCat_LeftUp_U);
        Assert.Equal("OK", converted.CurTierAlignResult);
        Assert.Equal("NG", converted.BatteryAlignResult);
        Assert.Equal("极片接带", converted.DefectResult);
        Assert.Equal("72", converted.CatTier);
        Assert.Equal("73", converted.AnoTier);
    }

    [Fact]
    public async Task Execute_ExcludePreservesLegacyStationAndReasonConversion()
    {
        var addresses = CreateAddresses("exclude");
        var client = new LegacyPlcSimulator();
        var source = CreateExcludeValues();
        client.SetReadValue(addresses.Trigger, 1);
        client.SetReadValue(
            addresses.String,
            source.Take(8).Cast<object>().ToArray());
        client.SetReadValue(addresses.Int, int.Parse(source[8]));
        var unit = CreateUnit(
            client,
            CreateOptions(
                addresses,
                EMDataType.Exclude,
                "MES-EXCLUDE"));
        var received = new List<ReadMDataReceivedData>();
        unit.MDataReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        var converted = Assert.IsType<ExcludeInfoReadData>(
            Assert.Single(received).ConvertedData);
        Assert.Equal("MES-EXCLUDE", converted.EquipID);
        Assert.Equal("C对齐度", converted.Station);
        Assert.Equal("极片到极片间距X NG", converted.Reason);
        Assert.Equal("8", converted.ElecID);
        Assert.Equal("正极", converted.Polarity);
    }

    [Fact]
    public async Task Execute_ResetCanBeDisabledWithoutChangingConversion()
    {
        var addresses = CreateAddresses("no-reset");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(addresses.Trigger, 1);
        client.SetReadValue(addresses.String, "raw");
        client.SetReadValue(addresses.Int, 1);
        var unit = CreateUnit(
            client,
            new ComUnit_ReadMDataOptions
            {
                Addr_TriggerReadData = addresses.Trigger,
                Addr_ReadIntData = addresses.Int,
                Addr_ReadStrData = addresses.String,
                DataType = EMDataType.Coil,
                IsReset = false,
                MachineNo = "MES"
            });
        var received = 0;
        unit.MDataReceived += _ => received++;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                "read:mdata.no-reset.trigger",
                "read:mdata.no-reset.int",
                "read:mdata.no-reset.string"
            ],
            client.Operations);
        Assert.Equal(1, received);
        Assert.Equal([1], client.GetValue(addresses.Trigger));
    }

    [Fact]
    public async Task Execute_ResetFailureStillPublishesConvertedData()
    {
        var addresses = CreateAddresses("reset-failure");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(addresses.Trigger, 1);
        client.SetReadValue(addresses.String, "raw");
        client.SetReadValue(addresses.Int, 1);
        client.FailWrite(addresses.Trigger);
        var unit = CreateUnit(
            client,
            CreateOptions(
                addresses,
                EMDataType.Coil,
                "MES"));
        var received = 0;
        unit.MDataReceived += _ => received++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                "read:mdata.reset-failure.trigger",
                "read:mdata.reset-failure.int",
                "read:mdata.reset-failure.string",
                "write:mdata.reset-failure.trigger=2"
            ],
            client.Operations);
        Assert.Equal(1, received);
    }

    [Fact]
    public async Task Execute_IntReadFailureSkipsStringButStillResets()
    {
        var addresses = CreateAddresses("int-failure");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(addresses.Trigger, 1);
        client.FailRead(addresses.Int);
        client.SetReadValue(addresses.String, "raw");
        var unit = CreateUnit(
            client,
            CreateOptions(
                addresses,
                EMDataType.Coil,
                "MES"));
        var received = 0;
        unit.MDataReceived += _ => received++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                "read:mdata.int-failure.trigger",
                "read:mdata.int-failure.int",
                "write:mdata.int-failure.trigger=2"
            ],
            client.Operations);
        Assert.Equal(0, received);
    }

    [Fact]
    public async Task Execute_StringReadFailureDoesNotPublishButStillResets()
    {
        var addresses = CreateAddresses("string-failure");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(addresses.Trigger, 1);
        client.SetReadValue(addresses.Int, 1);
        client.FailRead(addresses.String);
        var unit = CreateUnit(
            client,
            CreateOptions(
                addresses,
                EMDataType.Coil,
                "MES"));
        var received = 0;
        unit.MDataReceived += _ => received++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(
            [
                "read:mdata.string-failure.trigger",
                "read:mdata.string-failure.int",
                "read:mdata.string-failure.string",
                "write:mdata.string-failure.trigger=2"
            ],
            client.Operations);
        Assert.Equal(0, received);
    }

    [Fact]
    public async Task Execute_NonIntegerTriggerReturnsFalseWithoutDataReads()
    {
        var addresses = CreateAddresses("type");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(addresses.Trigger, "1");
        var unit = CreateUnit(
            client,
            CreateOptions(
                addresses,
                EMDataType.Coil,
                "MES"));

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(
            ["read:mdata.type.trigger"],
            client.Operations);
    }

    [Fact]
    public async Task Execute_CommunicationExceptionMarksUnitFaulted()
    {
        var addresses = CreateAddresses("exception");
        var client = new FakePlcClient
        {
            ReadHandler = (address, _) =>
            {
                if (address.AddrLabel == addresses.Int.AddrLabel)
                {
                    throw new InvalidOperationException(
                        "PLC data read failed");
                }

                return Task.FromResult(
                    new PlcReadResult(true, [1]));
            }
        };
        var unit = new ComUnit_ReadMData(
            client,
            CreateOptions(
                addresses,
                EMDataType.Coil,
                "MES"));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => unit.ExecuteAsync(CancellationToken.None).AsTask());

        Assert.Equal("PLC data read failed", exception.Message);
        Assert.Equal(ComUnitRuntimeState.Faulted, unit.State);
        Assert.Equal(ComUnitOperation.Execute, unit.LastError?.Operation);
        Assert.Equal(0, client.WriteCount);
    }

    [Fact]
    public async Task Execute_TriggerZeroReturnsTrueWithoutDataReads()
    {
        var addresses = CreateAddresses("idle");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(addresses.Trigger, 0);
        var unit = CreateUnit(
            client,
            CreateOptions(
                addresses,
                EMDataType.Coil,
                "MES"));

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(
            ["read:mdata.idle.trigger"],
            client.Operations);
    }

    [Fact]
    public async Task Execute_EmptyAddressesReturnFalseWithoutIo()
    {
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_ReadMDataOptions());

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    [Fact]
    public async Task Execute_EmptyIntAddressLabelReturnsFalseWithoutIo()
    {
        var addresses = CreateAddresses("empty-label");
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_ReadMDataOptions
            {
                Addr_TriggerReadData = addresses.Trigger,
                Addr_ReadIntData = new PLC.AddrInfo
                {
                    AddrLabel = string.Empty
                },
                Addr_ReadStrData = addresses.String
            });

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    [Fact]
    public async Task Execute_UnknownDataTypeReturnsFalseButStillResets()
    {
        var addresses = CreateAddresses("unknown-type");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(addresses.Trigger, 1);
        client.SetReadValue(addresses.String, "raw");
        client.SetReadValue(addresses.Int, 1);
        var unit = CreateUnit(
            client,
            CreateOptions(
                addresses,
                (EMDataType)99,
                "MES"));
        var received = 0;
        unit.MDataReceived += _ => received++;

        Assert.False(await unit.ExecuteAsync(CancellationToken.None));
        Assert.Equal(0, received);
        Assert.Equal(
            [
                "read:mdata.unknown-type.trigger",
                "read:mdata.unknown-type.int",
                "read:mdata.unknown-type.string",
                "write:mdata.unknown-type.trigger=2"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Execute_MalformedNumericValuePublishesPartialLegacyData()
    {
        var addresses = CreateAddresses("malformed");
        var source = CreateCoilValues();
        source[9] = "NOT-A-NUMBER";
        var client = new LegacyPlcSimulator();
        client.SetReadValue(addresses.Trigger, 1);
        client.SetReadValue(
            addresses.String,
            source.Take(31).Cast<object>().ToArray());
        client.SetReadValue(addresses.Int, int.Parse(source[31]));
        var unit = CreateUnit(
            client,
            CreateOptions(
                addresses,
                EMDataType.Coil,
                "MES"));
        var received = new List<ReadMDataReceivedData>();
        unit.MDataReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        var converted = Assert.IsType<DiecuttingReadData>(
            Assert.Single(received).ConvertedData);
        Assert.Equal("MES", converted.EquipID);
        Assert.Equal("OK", converted.PolarityResult);
        Assert.Null(converted.CoilTension);
        Assert.Null(converted.ElecID);
    }

    [Fact]
    public async Task Execute_RepeatedTriggersUseCurrentMachineNumberWithoutDeduplication()
    {
        var addresses = CreateAddresses("repeat");
        var client = new LegacyPlcSimulator();
        client.SetReadValue(addresses.Trigger, 1);
        client.SetReadValue(addresses.String, "raw");
        client.SetReadValue(addresses.Int, 1);
        var machineNo = "MES-ONE";
        var unit = CreateUnit(
            client,
            new ComUnit_ReadMDataOptions
            {
                Addr_TriggerReadData = addresses.Trigger,
                Addr_ReadIntData = addresses.Int,
                Addr_ReadStrData = addresses.String,
                DataType = EMDataType.Coil,
                IsReset = false,
                MachineNoProvider = () => machineNo
            });
        var received = new List<ReadMDataReceivedData>();
        unit.MDataReceived += received.Add;

        Assert.True(await unit.ExecuteAsync(CancellationToken.None));
        machineNo = "MES-TWO";
        Assert.True(await unit.ExecuteAsync(CancellationToken.None));

        Assert.Equal(2, received.Count);
        Assert.Equal("MES-ONE", received[0].Values[0]);
        Assert.Equal("MES-TWO", received[1].Values[0]);
        Assert.Equal(
            [
                "read:mdata.repeat.trigger",
                "read:mdata.repeat.int",
                "read:mdata.repeat.string",
                "read:mdata.repeat.trigger",
                "read:mdata.repeat.int",
                "read:mdata.repeat.string"
            ],
            client.Operations);
    }

    [Fact]
    public async Task Write_IsNotSupportedAndDoesNotAccessPlc()
    {
        var client = new LegacyPlcSimulator();
        var unit = CreateUnit(
            client,
            new ComUnit_ReadMDataOptions());

        Assert.False(
            await unit.WriteAsync(
                "1",
                ["data"],
                CancellationToken.None));
        Assert.Empty(client.Operations);
    }

    [Fact]
    public void Addresses_PreserveAllLegacyFieldsAndDirections()
    {
        var addresses = CreateAddresses("fields");
        var unit = CreateUnit(
            new LegacyPlcSimulator(),
            CreateOptions(
                addresses,
                EMDataType.Coil,
                "MES"));

        Assert.Equal(
            [
                "Addr_TriggerReadData",
                "Addr_ReadIntData",
                "Addr_ReadStrData"
            ],
            unit.Addresses.Select(address => address.Name));
        Assert.Equal(
            [
                ComUnitAddressAccess.ReadWrite,
                ComUnitAddressAccess.Read,
                ComUnitAddressAccess.Read
            ],
            unit.Addresses.Select(address => address.Access));
        Assert.Equal(
            [
                "mdata.fields.trigger",
                "mdata.fields.int",
                "mdata.fields.string"
            ],
            unit.Addresses.Select(address => address.Address));
        Assert.All(
            unit.Addresses,
            address => Assert.True(address.IsConfigured));
    }

    [Fact]
    public void EMDataType_PreservesLegacyNumericValues()
    {
        Assert.Equal(0, (int)EMDataType.Coil);
        Assert.Equal(1, (int)EMDataType.Battery);
        Assert.Equal(2, (int)EMDataType.Exclude);
        Assert.Equal(3, Enum.GetValues<EMDataType>().Length);
    }

    private static ComUnit_ReadMData CreateUnit(
        LegacyPlcSimulator client,
        ComUnit_ReadMDataOptions options,
        TimeProvider? timeProvider = null)
        => new(client, options, timeProvider);

    private static (
        PLC.AddrInfo Trigger,
        PLC.AddrInfo Int,
        PLC.AddrInfo String) CreateAddresses(string prefix)
        => (
            SimulatedAddress.Create($"mdata.{prefix}.trigger"),
            SimulatedAddress.Create($"mdata.{prefix}.int"),
            SimulatedAddress.Create($"mdata.{prefix}.string"));

    private static ComUnit_ReadMDataOptions CreateOptions(
        (
            PLC.AddrInfo Trigger,
            PLC.AddrInfo Int,
            PLC.AddrInfo String) addresses,
        EMDataType dataType,
        string machineNo)
        => new()
        {
            Addr_TriggerReadData = addresses.Trigger,
            Addr_ReadIntData = addresses.Int,
            Addr_ReadStrData = addresses.String,
            DataType = dataType,
            MachineNo = machineNo
        };

    private static string[] CreateCoilValues()
    {
        var values = Enumerable.Repeat("0", 32).ToArray();
        values[0] = "IGNORED";
        values[1] = "2026-12-05 10:00:00";
        values[2] = "OP";
        values[3] = "ORDER";
        values[4] = "2026-12-05 09:00:00";
        values[5] = "COIL";
        values[6] = "ELEC-CUTTER";
        values[7] = "TAB-CUTTER";
        values[8] = "1";
        values[9] = "1234";
        values[10] = "10";
        values[11] = "11";
        values[12] = "12";
        values[13] = "1300";
        values[14] = "1400";
        values[15] = "1500";
        values[16] = "1600";
        values[17] = "1700";
        values[18] = "1800";
        values[19] = "1900";
        values[20] = "2000";
        values[21] = "2100";
        values[22] = "1";
        values[23] = "31";
        values[24] = "2400";
        values[25] = "2500";
        values[26] = "2600";
        values[27] = "2700";
        values[28] = "2800";
        values[29] = "2900";
        values[30] = "ELECTRODE";
        values[31] = "1";
        return values;
    }

    private static string[] CreateBatteryValues()
    {
        var values = Enumerable.Repeat("0", 74).ToArray();
        values[0] = "IGNORED";
        values[1] = "2026-12-05 10:00:00";
        values[2] = "OP";
        values[3] = "ORDER";
        values[4] = "BATTERY";
        values[5] = "ANO-COIL";
        values[6] = "CAT-COIL";
        values[7] = "SEPA-COIL";
        values[8] = "TAPE-1";
        values[9] = "TAPE-2";
        values[10] = "123";
        values[11] = "456";
        values[12] = "2";
        values[13] = "2";
        values[14] = "10";
        for (var index = 15; index <= 30; index++)
        {
            values[index] = ((index + 1) * 100).ToString();
        }

        values[17] = "1700";
        values[18] = "1800";
        values[31] = "200";
        values[32] = "300";
        values[33] = "33";
        values[34] = "34";
        values[35] = "35";
        values[36] = "36";
        values[37] = "37";
        values[38] = "38";
        values[39] = "ELECTRODE";
        values[40] = "0";
        values[41] = "0";
        values[42] = "1";
        for (var index = 43; index <= 50; index++)
        {
            values[index] = ((index + 1) * 100).ToString();
        }

        values[51] = "1";
        values[52] = "1234";
        values[53] = "5678";
        values[54] = "54";
        values[55] = "5500";
        values[56] = "5600";
        values[57] = "5700";
        values[58] = "5800";
        values[59] = "5900";
        values[60] = "6000";
        values[61] = "6100";
        values[62] = "6200";
        values[63] = "6300";
        values[64] = "6400";
        values[65] = "6500";
        values[66] = "1";
        values[67] = "31";
        values[68] = "6800";
        values[69] = "6900";
        values[70] = "7000";
        values[71] = "7100";
        values[72] = "72";
        values[73] = "73";
        return values;
    }

    private static string[] CreateExcludeValues()
    {
        return
        [
            "IGNORED",
            "OP",
            "ORDER",
            "COIL",
            "2026-12-05 10:00:00",
            "1",
            "4",
            "8",
            "8"
        ];
    }
}

using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class PlcCommunicationUnitEnableTests
{
    [Fact]
    public void Registration_DisabledUnits_AreNotCreated()
    {
        var client = new FakePlcClient();

        Assert.Empty(
            PlcCommunicationUnitRegistration.CreateLimitVerify(
                client,
                new ComUnit_LimitVerifyOptions
                {
                    IsEnabled = false
                }));
        Assert.Empty(
            PlcCommunicationUnitRegistration.CreateEquipState(
                client,
                new ComUnit_EquipStateOptions
                {
                    IsEnabled = false
                }));
        Assert.Empty(
            PlcCommunicationUnitRegistration.CreateReadMData(
                client,
                new ComUnit_ReadMDataOptions
                {
                    IsEnabled = false
                }));
        Assert.Empty(
            PlcCommunicationUnitRegistration.CreateCompInstall(
                client,
                new ComUnit_CompInstallOptions
                {
                    IsEnabled = false
                }));
        Assert.Empty(
            PlcCommunicationUnitRegistration.CreateObtainProcPar(
                client,
                new ComUnit_ObtainProcParOptions
                {
                    IsEnabled = false
                }));
        Assert.Empty(
            PlcCommunicationUnitRegistration.CreateCodeReplace(
                client,
                new ComUnit_CodeReplaceOptions
                {
                    IsEnabled = false
                }));

        Assert.Equal(0, client.ReadCount);
        Assert.Equal(0, client.WriteCount);
    }
}

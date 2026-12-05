namespace Mes121.DevicePlugin.Plc;

public interface IPlcClientFactory
{
	IPlcClient Create(string portName, PlcConnectionSettings settings);
}

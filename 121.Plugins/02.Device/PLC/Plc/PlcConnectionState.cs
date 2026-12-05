namespace Mes121.DevicePlugin.Plc;

public enum PlcConnectionState
{
	Disconnected,
	Connecting,
	Connected,
	Reconnecting,
	Faulted,
	Disposed
}

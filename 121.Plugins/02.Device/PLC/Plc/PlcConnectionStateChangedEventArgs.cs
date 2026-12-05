using System;

namespace Mes121.DevicePlugin.Plc;

public sealed class PlcConnectionStateChangedEventArgs(string portName, PlcConnectionState oldState, PlcConnectionState newState, int reconnectAttempt, DateTimeOffset timestamp, Exception? exception) : EventArgs
{
	public string PortName { get; } = portName ?? throw new ArgumentNullException("portName");

	public PlcConnectionState OldState { get; } = oldState;

	public PlcConnectionState NewState { get; } = newState;

	public int ReconnectAttempt { get; } = reconnectAttempt;

	public DateTimeOffset Timestamp { get; } = timestamp;

	public Exception? Exception { get; } = exception;
}

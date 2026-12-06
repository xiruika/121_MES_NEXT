using System;
using System.Threading;
using System.Threading.Tasks;
using PLC;

namespace Mes121.DevicePlugin.Plc;

public interface IPlcClient : IAsyncDisposable
{
	event EventHandler<PlcClientMessageEventArgs>? MessageReceived;

	Task<bool> ConnectAsync(CancellationToken cancellationToken);

	Task<bool> ReconnectAsync(CancellationToken cancellationToken);

	Task<bool> GetConnectedStateAsync(CancellationToken cancellationToken);

	Task DisconnectAsync(CancellationToken cancellationToken);

	Task<PlcReadResult> ReadAsync(
		AddrInfo address,
		CancellationToken cancellationToken);

	Task<bool> WriteAsync(
		AddrInfo address,
		string value,
		CancellationToken cancellationToken);
}

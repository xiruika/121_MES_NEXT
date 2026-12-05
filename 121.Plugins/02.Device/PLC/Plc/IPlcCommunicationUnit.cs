using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Mes121.DevicePlugin.Plc;

public interface IPlcCommunicationUnit
{
	string Key { get; }

	string Name { get; }

	bool IsEnabled { get; set; }

	IReadOnlyList<ComUnitAddressConfiguration> Addresses { get; }

	ComUnitRuntimeState State { get; }

	ComUnitError? LastError { get; }

	ValueTask<bool> ExecuteAsync(CancellationToken cancellationToken);

	ValueTask<bool> WriteAsync(
		string result,
		string[]? data,
		CancellationToken cancellationToken);

	ValueTask StopAsync(CancellationToken cancellationToken);
}

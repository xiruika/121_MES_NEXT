using System;
using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Plc;

public sealed class LegacyPlcClientFactory : IPlcClientFactory
{
	private readonly ILogService _logService;

	private readonly TimeProvider _timeProvider;

	public LegacyPlcClientFactory(ILogService logService, TimeProvider? timeProvider = null)
	{
		_logService = logService ?? throw new ArgumentNullException("logService");
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	public IPlcClient Create(string portName, PlcConnectionSettings settings)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(portName, "portName");
		ArgumentNullException.ThrowIfNull(settings, "settings");
		return new LegacyPlcClient(portName, settings, _logService, _timeProvider);
	}
}

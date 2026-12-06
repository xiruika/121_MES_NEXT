using System;
using System.Collections.Generic;
using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 将经过校验的 PLC 配置统一装配为 Signal 和 MES 两个运行端口。
/// </summary>
public sealed class PlcRuntimeFactory
{
	private readonly IPlcClientFactory _clientFactory;

	private readonly ILogService _logService;

	private readonly TimeProvider _timeProvider;

	public PlcRuntimeFactory(
		IPlcClientFactory clientFactory,
		ILogService logService,
		TimeProvider? timeProvider = null)
	{
		_clientFactory = clientFactory
			?? throw new ArgumentNullException(nameof(clientFactory));
		_logService = logService
			?? throw new ArgumentNullException(nameof(logService));
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	public PlcPortManager Create(PlcPluginOptions configuration)
	{
		ArgumentNullException.ThrowIfNull(configuration);
		ValidateConfiguration(configuration);

		var portManager = new PlcPortManager(
			_clientFactory,
			_logService,
			_timeProvider);
		if (!configuration.IsEnabled)
		{
			return portManager;
		}

		try
		{
			RegisterSignalPort(
				portManager,
				configuration.SignalPort!);
			RegisterMesPort(
				portManager,
				configuration.MesPort!);
			return portManager;
		}
		catch (Exception registrationException)
		{
			try
			{
				portManager.DisposeAsync()
					.AsTask()
					.GetAwaiter()
					.GetResult();
			}
			catch (Exception cleanupException)
			{
				throw new AggregateException(
					"PLC 端口装配失败，且无法释放已创建资源。",
					registrationException,
					cleanupException);
			}

			throw;
		}
	}

	private void RegisterSignalPort(
		PlcPortManager portManager,
		PlcSignalPortOptions options)
	{
		portManager.RegisterPort(
			options.PortOptions,
			client => CreateSignalCommunicationUnits(
				client,
				options));
	}

	private void RegisterMesPort(
		PlcPortManager portManager,
		PlcMesPortOptions options)
	{
		portManager.RegisterPort(
			options.PortOptions,
			client => CreateMesCommunicationUnits(
				client,
				options));
	}

	private IReadOnlyList<IPlcCommunicationUnit>
		CreateSignalCommunicationUnits(
			IPlcClient client,
			PlcSignalPortOptions options)
	{
		var units = new List<IPlcCommunicationUnit>(30);
		if (options.HeartBeat.IsEnabled)
		{
			units.Add(
				new ComUnit_HeartBeat(
					client,
					options.HeartBeat,
					_timeProvider));
		}

		if (options.AcqSignal.IsEnabled)
		{
			units.Add(
				new ComUnit_AcqSignal(
					client,
					options.AcqSignal));
		}

		foreach (var scanSignal in options.ScanSignals)
		{
			if (scanSignal.IsEnabled)
			{
				units.Add(
					new ComUnit_ScanSignal(
						client,
						scanSignal,
						_timeProvider));
			}
		}

		if (options.LimitVerify.IsEnabled)
		{
			units.Add(
				new ComUnit_LimitVerify(
					client,
					options.LimitVerify,
					_timeProvider));
		}

		foreach (var compInstall in options.CompInstalls)
		{
			if (compInstall.IsEnabled)
			{
				units.Add(
					new ComUnit_CompInstall(
						client,
						compInstall,
						_timeProvider));
			}
		}

		if (options.ObtainProcPar.IsEnabled)
		{
			units.Add(
				new ComUnit_ObtainProcPar(
					client,
					options.ObtainProcPar));
		}

		return units;
	}

	private IReadOnlyList<IPlcCommunicationUnit>
		CreateMesCommunicationUnits(
			IPlcClient client,
			PlcMesPortOptions options)
	{
		var units = new List<IPlcCommunicationUnit>(8);
		foreach (var readMData in options.ReadMDatas)
		{
			if (readMData.IsEnabled)
			{
				units.Add(
					new ComUnit_ReadMData(
						client,
						readMData,
						_timeProvider));
			}
		}

		if (options.CodeReplace.IsEnabled)
		{
			units.Add(
				new ComUnit_CodeReplace(
					client,
					options.CodeReplace,
					_timeProvider));
		}

		if (options.EquipState.IsEnabled)
		{
			units.Add(
				new ComUnit_EquipState(
					client,
					options.EquipState,
					_timeProvider));
		}

		return units;
	}

	private static void ValidateConfiguration(
		PlcPluginOptions configuration)
	{
		configuration.Validate();
		if (!configuration.IsEnabled)
		{
			return;
		}

		var errors = new List<string>();
		PlcConfigurationSemanticValidator.Validate(
			configuration,
			errors);
		if (errors.Count == 0)
		{
			return;
		}

		throw new ArgumentException(
			"PLC 运行装配前配置校验失败："
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, errors),
			nameof(configuration));
	}
}

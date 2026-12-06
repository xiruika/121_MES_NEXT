using System;
using System.Collections.Generic;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 为端口注册工厂提供显式的通讯单元启用规则。
/// </summary>
public static class PlcCommunicationUnitRegistration
{
	public static IReadOnlyList<IPlcCommunicationUnit> CreateAcqSignal(
		IPlcClient client,
		ComUnit_AcqSignalOptions options)
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		ArgumentNullException.ThrowIfNull(options, nameof(options));
		if (!options.IsEnabled)
		{
			return Array.Empty<IPlcCommunicationUnit>();
		}

		return
		[
			new ComUnit_AcqSignal(client, options)
		];
	}

	public static IReadOnlyList<IPlcCommunicationUnit> CreateHeartBeat(
		IPlcClient client,
		ComUnit_HeartBeatOptions options,
		TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		ArgumentNullException.ThrowIfNull(options, nameof(options));
		if (!options.IsEnabled)
		{
			return Array.Empty<IPlcCommunicationUnit>();
		}

		return
		[
			new ComUnit_HeartBeat(client, options, timeProvider)
		];
	}

	public static IReadOnlyList<IPlcCommunicationUnit> CreateScanSignal(
		IPlcClient client,
		ComUnit_ScanSignalOptions options,
		TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		ArgumentNullException.ThrowIfNull(options, nameof(options));
		if (!options.IsEnabled)
		{
			return Array.Empty<IPlcCommunicationUnit>();
		}

		return
		[
			new ComUnit_ScanSignal(client, options, timeProvider)
		];
	}

	public static IReadOnlyList<IPlcCommunicationUnit> CreateLimitVerify(
		IPlcClient client,
		ComUnit_LimitVerifyOptions options,
		TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		ArgumentNullException.ThrowIfNull(options, nameof(options));
		if (!options.IsEnabled)
		{
			return Array.Empty<IPlcCommunicationUnit>();
		}

		return
		[
			new ComUnit_LimitVerify(client, options, timeProvider)
		];
	}

	public static IReadOnlyList<IPlcCommunicationUnit> CreateEquipState(
		IPlcClient client,
		ComUnit_EquipStateOptions options,
		TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		ArgumentNullException.ThrowIfNull(options, nameof(options));
		if (!options.IsEnabled)
		{
			return Array.Empty<IPlcCommunicationUnit>();
		}

		return
		[
			new ComUnit_EquipState(client, options, timeProvider)
		];
	}

	public static IReadOnlyList<IPlcCommunicationUnit> CreateReadMData(
		IPlcClient client,
		ComUnit_ReadMDataOptions options,
		TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		ArgumentNullException.ThrowIfNull(options, nameof(options));
		if (!options.IsEnabled)
		{
			return Array.Empty<IPlcCommunicationUnit>();
		}

		return
		[
			new ComUnit_ReadMData(client, options, timeProvider)
		];
	}

	public static IReadOnlyList<IPlcCommunicationUnit> CreateCompInstall(
		IPlcClient client,
		ComUnit_CompInstallOptions options,
		TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		ArgumentNullException.ThrowIfNull(options, nameof(options));
		if (!options.IsEnabled)
		{
			return Array.Empty<IPlcCommunicationUnit>();
		}

		return
		[
			new ComUnit_CompInstall(client, options, timeProvider)
		];
	}

	public static IReadOnlyList<IPlcCommunicationUnit> CreateObtainProcPar(
		IPlcClient client,
		ComUnit_ObtainProcParOptions options)
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		ArgumentNullException.ThrowIfNull(options, nameof(options));
		if (!options.IsEnabled)
		{
			return Array.Empty<IPlcCommunicationUnit>();
		}

		return
		[
			new ComUnit_ObtainProcPar(client, options)
		];
	}

	public static IReadOnlyList<IPlcCommunicationUnit> CreateCodeReplace(
		IPlcClient client,
		ComUnit_CodeReplaceOptions options,
		TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		ArgumentNullException.ThrowIfNull(options, nameof(options));
		if (!options.IsEnabled)
		{
			return Array.Empty<IPlcCommunicationUnit>();
		}

		return
		[
			new ComUnit_CodeReplace(client, options, timeProvider)
		];
	}

	public static IReadOnlyList<IPlcCommunicationUnit> CreateUnloadReport(
		IPlcClient client,
		ComUnit_UnloadReportOptions options,
		TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		ArgumentNullException.ThrowIfNull(options, nameof(options));

		return
		[
			new ComUnit_UnloadReport(client, options, timeProvider)
		];
	}

	public static IReadOnlyList<IPlcCommunicationUnit> CreateCompRemoval(
		IPlcClient client,
		ComUnit_CompRemovalOptions options,
		TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		ArgumentNullException.ThrowIfNull(options, nameof(options));

		return
		[
			new ComUnit_CompRemoval(client, options, timeProvider)
		];
	}
}

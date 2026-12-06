using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 迁移旧 <c>ComModule.ComUnit_CompInstall</c> 的扫码、上机、
/// 下机、工装使用次数清零和结果回写语义。
/// </summary>
public sealed class ComUnit_CompInstall : ComUnit
{
	private static readonly HashSet<EScanType> ToolingUsageTypes =
	[
		EScanType.AnoTabCut,
		EScanType.AnoElecCut,
		EScanType.CatTabCut,
		EScanType.CatElecCut,
		EScanType.C_SepaCut,
		EScanType.D_SepaCut,
		EScanType.E_SepaCut,
		EScanType.CodeTapeCut
	];

	private readonly IPlcClient _client;

	private readonly TimeProvider _timeProvider;

	private DateTimeOffset _lastFoolProofTime;

	private DateTimeOffset _lastToolingUsageTime;

	private int _isToolingUsageEnabled;

	public ComUnit_CompInstall(
		IPlcClient client,
		ComUnit_CompInstallOptions options,
		TimeProvider? timeProvider = null)
		: base(
			options?.Key ?? throw new ArgumentNullException(nameof(options)),
			options.Name,
			new[]
			{
				new ComUnitAddressConfiguration(
					nameof(Address_Acq),
					options.Address_Acq?.AddrLabel,
					ComUnitAddressAccess.ReadWrite),
				new ComUnitAddressConfiguration(
					nameof(Address_Install),
					options.Address_Install?.AddrLabel,
					ComUnitAddressAccess.ReadWrite),
				new ComUnitAddressConfiguration(
					nameof(Address_ComponentCode),
					options.Address_ComponentCode?.AddrLabel,
					ComUnitAddressAccess.ReadWrite),
				new ComUnitAddressConfiguration(
					nameof(Address_Removal),
					options.Address_Removal?.AddrLabel,
					ComUnitAddressAccess.ReadWrite),
				new ComUnitAddressConfiguration(
					nameof(Address_RemovalCode),
					options.Address_RemovalCode?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Address_RemovalState),
					options.Address_RemovalState?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Address_RemovalQty),
					options.Address_RemovalQty?.AddrLabel,
					ComUnitAddressAccess.ReadWrite),
				new ComUnitAddressConfiguration(
					nameof(Address_InstallResult),
					options.Address_InstallResult?.AddrLabel,
					ComUnitAddressAccess.Write),
				new ComUnitAddressConfiguration(
					nameof(Address_Data),
					options.Address_Data?.AddrLabel,
					ComUnitAddressAccess.Write),
				new ComUnitAddressConfiguration(
					nameof(Address_MaxQty),
					options.Address_MaxQty?.AddrLabel,
					ComUnitAddressAccess.Write),
				new ComUnitAddressConfiguration(
					nameof(Address_AlertQty),
					options.Address_AlertQty?.AddrLabel,
					ComUnitAddressAccess.Write),
				new ComUnitAddressConfiguration(
					nameof(Address_UsedQty),
					options.Address_UsedQty?.AddrLabel,
					ComUnitAddressAccess.Write),
				new ComUnitAddressConfiguration(
					nameof(Address_RemovalResult),
					options.Address_RemovalResult?.AddrLabel,
					ComUnitAddressAccess.Write)
			})
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		_client = client;
		_timeProvider = timeProvider ?? TimeProvider.System;
		Address_Acq = options.Address_Acq;
		Address_Install = options.Address_Install;
		Address_ComponentCode = options.Address_ComponentCode;
		Address_Removal = options.Address_Removal;
		Address_RemovalCode = options.Address_RemovalCode;
		Address_RemovalState = options.Address_RemovalState;
		Address_RemovalQty = options.Address_RemovalQty;
		IsReset = options.IsReset;
		FoolProofTime = options.FoolProofTime;
		DeviceID = options.DeviceID;
		ScanType = options.ScanType;
		CodeLength = options.CodeLength;
		IsSendInstallResult = options.IsSendInstallResult;
		Address_InstallResult = options.Address_InstallResult;
		IsSendCode = options.IsSendCode;
		Address_Data = options.Address_Data;
		IsSendQty = options.IsSendQty;
		Address_MaxQty = options.Address_MaxQty;
		Address_AlertQty = options.Address_AlertQty;
		Address_UsedQty = options.Address_UsedQty;
		IsSendRemovalResult = options.IsSendRemovalResult;
		Address_RemovalResult = options.Address_RemovalResult;
		_isToolingUsageEnabled =
			options.IsToolingUsageEnabled ? 1 : 0;
		UploadToolUsageTimeSpan =
			options.UploadToolUsageTimeSpan;
		_lastFoolProofTime = _timeProvider.GetUtcNow();
		_lastToolingUsageTime = _lastFoolProofTime;
	}

	public AddrInfo? Address_Acq { get; }

	public AddrInfo? Address_Install { get; }

	public AddrInfo? Address_ComponentCode { get; }

	public AddrInfo? Address_Removal { get; }

	public AddrInfo? Address_RemovalCode { get; }

	public AddrInfo? Address_RemovalState { get; }

	public AddrInfo? Address_RemovalQty { get; }

	public bool IsReset { get; set; }

	public int FoolProofTime { get; set; }

	public int DeviceID { get; set; }

	public EScanType ScanType { get; set; }

	public int CodeLength { get; set; }

	public bool IsSendInstallResult { get; set; }

	public AddrInfo? Address_InstallResult { get; }

	public bool IsSendCode { get; set; }

	public AddrInfo? Address_Data { get; }

	public bool IsSendQty { get; set; }

	public AddrInfo? Address_MaxQty { get; }

	public AddrInfo? Address_AlertQty { get; }

	public AddrInfo? Address_UsedQty { get; }

	public bool IsSendRemovalResult { get; set; }

	public AddrInfo? Address_RemovalResult { get; }

	public bool IsToolingUsageEnabled
	{
		get => Volatile.Read(in _isToolingUsageEnabled) != 0;
		set => Volatile.Write(
			ref _isToolingUsageEnabled,
			value ? 1 : 0);
	}

	public double UploadToolUsageTimeSpan { get; set; }

	public event Action<ScanSignalData>? ScanSignalReceived;

	public event Action<InstallCodeReceivedData>? InstallCodeReceived;

	public event Action<EquipUnloadData>? UnloadSignalReceived;

	protected override async ValueTask<bool> ExecuteCoreAsync(
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		var ret = true;

		if (IsConfigured(Address_Acq))
		{
			var value = await _client
				.ReadAsync(Address_Acq!, cancellationToken)
				.ConfigureAwait(false);
			var flag = value.Succeeded;

			if (flag
				&& value.Values.Length > 0
				&& value.Values[0] is int state)
			{
				if (state == 1)
				{
					if (IsReset)
					{
						flag = await _client
							.WriteAsync(
								Address_Acq!,
								"0",
								cancellationToken)
							.ConfigureAwait(false);
					}

					var now = _timeProvider.GetUtcNow();
					if ((now - _lastFoolProofTime)
							.TotalMilliseconds > FoolProofTime)
					{
						_lastFoolProofTime = now;
						ScanSignalReceived?.Invoke(
							new ScanSignalData(
								now.LocalDateTime,
								true,
								DeviceID,
								ScanType));
					}
				}

				ret = flag;
			}
		}

		if (IsConfigured(Address_Install)
			&& IsConfigured(Address_ComponentCode))
		{
			var value = await _client
				.ReadAsync(Address_Install!, cancellationToken)
				.ConfigureAwait(false);
			var flag = value.Succeeded;

			if (flag
				&& value.Values.Length > 0
				&& value.Values[0] is int state)
			{
				if (state == 1)
				{
					if (IsReset)
					{
						flag = await _client
							.WriteAsync(
								Address_Install!,
								"0",
								cancellationToken)
							.ConfigureAwait(false);
					}

					var now = _timeProvider.GetUtcNow();
					if ((now - _lastFoolProofTime)
							.TotalMilliseconds > FoolProofTime)
					{
						_lastFoolProofTime = now;
						var codeResult = await _client
							.ReadAsync(
								Address_ComponentCode!,
								cancellationToken)
							.ConfigureAwait(false);
						flag = codeResult.Succeeded;
						var code = flag
							&& codeResult.Values.Length > 0
							? codeResult.Values[0].ToString()!
							: string.Empty;

						if (code.Length > 0
							&& code.Length >= CodeLength)
						{
							InstallCodeReceived?.Invoke(
								new InstallCodeReceivedData(
									now.LocalDateTime,
									code,
									ScanType));
						}
					}
				}

				ret = flag;
			}
		}

		if (IsConfigured(Address_Removal))
		{
			var value = await _client
				.ReadAsync(Address_Removal!, cancellationToken)
				.ConfigureAwait(false);
			var flag = value.Succeeded;

			if (flag
				&& value.Values.Length > 0
				&& value.Values[0] is int state)
			{
				if (state == 1)
				{
					if (IsReset)
					{
						await _client
							.WriteAsync(
								Address_Removal!,
								"0",
								cancellationToken)
							.ConfigureAwait(false);
					}

					if (!IsConfigured(Address_RemovalCode)
						|| !IsConfigured(Address_RemovalState))
					{
						flag = false;
					}
					else
					{
						var codeResult = await _client
							.ReadAsync(
								Address_RemovalCode!,
								cancellationToken)
							.ConfigureAwait(false);
						var stateResult = await _client
							.ReadAsync(
								Address_RemovalState!,
								cancellationToken)
							.ConfigureAwait(false);
						flag = stateResult.Succeeded
							&& codeResult.Succeeded;

						if (flag
							&& codeResult.Values.Length > 0
							&& stateResult.Values.Length > 0)
						{
							UnloadSignalReceived?.Invoke(
								new EquipUnloadData(
									1,
									_timeProvider
										.GetLocalNow()
										.DateTime,
									codeResult.Values[0].ToString()!,
									stateResult.Values[0].ToString()!,
									ScanType));
						}
					}
				}

				ret = flag;
			}
		}

		if (IsToolingUsageTracked(ScanType)
			&& IsToolingUsageEnabled)
		{
			var now = _timeProvider.GetUtcNow();
			if ((now - _lastToolingUsageTime).TotalSeconds
				> UploadToolUsageTimeSpan)
			{
				_lastToolingUsageTime = now;
				if (IsConfigured(Address_RemovalCode)
					&& IsConfigured(Address_RemovalQty))
				{
					var codeResult = await _client
						.ReadAsync(
							Address_RemovalCode!,
							cancellationToken)
						.ConfigureAwait(false);
					var qtyResult = await _client
						.ReadAsync(
							Address_RemovalQty!,
							cancellationToken)
						.ConfigureAwait(false);
					var flag = qtyResult.Succeeded
						&& codeResult.Succeeded;

					if (flag
						&& codeResult.Values.Length > 0
						&& qtyResult.Values.Length > 0)
					{
						await _client
							.WriteAsync(
								Address_RemovalQty!,
								"0",
								cancellationToken)
							.ConfigureAwait(false);
						UnloadSignalReceived?.Invoke(
							new EquipUnloadData(
								2,
								now.LocalDateTime,
								codeResult.Values[0].ToString()!,
								qtyResult.Values[0].ToString()!,
								ScanType));
					}
				}
			}
		}

		return ret;
	}

	protected override async ValueTask<bool> WriteCoreAsync(
		string result,
		string[]? data,
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		var ret = true;

		if (data is not null)
		{
			if (IsSendQty
				&& !string.IsNullOrEmpty(result)
				&& result == "1")
			{
				if (data.Length >= 3)
				{
					if (Address_MaxQty is not null)
					{
						ret = await _client
							.WriteAsync(
								Address_MaxQty,
								data[0],
								cancellationToken)
							.ConfigureAwait(false);
					}

					if (Address_AlertQty is not null)
					{
						ret = await _client
							.WriteAsync(
								Address_AlertQty,
								data[1],
								cancellationToken)
							.ConfigureAwait(false);
					}

					if (Address_UsedQty is not null)
					{
						ret = await _client
							.WriteAsync(
								Address_UsedQty,
								data[2],
								cancellationToken)
							.ConfigureAwait(false);
					}
				}
				else
				{
					ret = false;
				}
			}

			if (IsSendCode && ret && result == "1")
			{
				if (Address_Data is not null && data.Length >= 4)
				{
					ret = await _client
						.WriteAsync(
							Address_Data,
							data[3],
							cancellationToken)
						.ConfigureAwait(false);
				}
				else
				{
					ret = false;
				}
			}

			if (IsSendInstallResult && ret)
			{
				if (Address_InstallResult is not null
					&& !string.IsNullOrEmpty(result))
				{
					ret = await _client
						.WriteAsync(
							Address_InstallResult,
							result,
							cancellationToken)
						.ConfigureAwait(false);
				}
				else
				{
					ret = false;
				}
			}

			if (result == "1"
				&& IsConfigured(Address_ComponentCode))
			{
				await _client
					.WriteAsync(
						Address_ComponentCode!,
						string.Empty,
						cancellationToken)
					.ConfigureAwait(false);
			}

			if (result == "1"
				&& IsToolingUsageTracked(ScanType)
				&& !IsToolingUsageEnabled)
			{
				_lastToolingUsageTime =
					_timeProvider.GetUtcNow();
				IsToolingUsageEnabled = true;
			}
		}
		else if (IsSendRemovalResult)
		{
			if (IsConfigured(Address_RemovalResult)
				&& !string.IsNullOrEmpty(result))
			{
				ret = await _client
					.WriteAsync(
						Address_RemovalResult!,
						result,
						cancellationToken)
					.ConfigureAwait(false);
			}
			else
			{
				ret = false;
			}
		}

		return ret;
	}

	private static bool IsToolingUsageTracked(EScanType scanType)
		=> ToolingUsageTypes.Contains(scanType);

	private static bool IsConfigured(AddrInfo? address)
		=> address is not null
			&& !string.IsNullOrEmpty(address.AddrLabel);
}

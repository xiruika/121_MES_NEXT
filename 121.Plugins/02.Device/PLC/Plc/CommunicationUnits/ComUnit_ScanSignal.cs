using System;
using System.Threading;
using System.Threading.Tasks;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 迁移旧 <c>ComModule.ComUnit_ScanSignal</c> 的扫码、下料、防呆和回写顺序。
/// </summary>
public sealed class ComUnit_ScanSignal : ComUnit
{
	private readonly IPlcClient _client;

	private readonly TimeProvider _timeProvider;

	private DateTimeOffset _lastSignalTime;

	public ComUnit_ScanSignal(
		IPlcClient client,
		ComUnit_ScanSignalOptions options,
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
					nameof(Address_Unload),
					options.Address_Unload?.AddrLabel,
					ComUnitAddressAccess.ReadWrite),
				new ComUnitAddressConfiguration(
					nameof(Address_UnloadCode),
					options.Address_UnloadCode?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Address_UnloadQty),
					options.Address_UnloadQty?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Address_Result),
					options.Address_Result?.AddrLabel,
					ComUnitAddressAccess.Write),
				new ComUnitAddressConfiguration(
					nameof(Address_Data),
					options.Address_Data?.AddrLabel,
					ComUnitAddressAccess.Write),
				new ComUnitAddressConfiguration(
					nameof(Address_Qty),
					options.Address_Qty?.AddrLabel,
					ComUnitAddressAccess.Write),
				new ComUnitAddressConfiguration(
					nameof(Address_UnloadResult),
					options.Address_UnloadResult?.AddrLabel,
					ComUnitAddressAccess.Write)
			})
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		_client = client;
		_timeProvider = timeProvider ?? TimeProvider.System;
		Address_Acq = options.Address_Acq;
		Address_Unload = options.Address_Unload;
		Address_UnloadCode = options.Address_UnloadCode;
		Address_UnloadQty = options.Address_UnloadQty;
		IsReset = options.IsReset;
		FoolProofTime = options.FoolProofTime;
		DeviceID = options.DeviceID;
		ScanType = options.ScanType;
		CodeLength = options.CodeLength;
		IsSendResult = options.IsSendResult;
		Address_Result = options.Address_Result;
		IsSendData = options.IsSendData;
		Address_Data = options.Address_Data;
		IsSendQty = options.IsSendQty;
		Address_Qty = options.Address_Qty;
		IsSendUnloadResult = options.IsSendUnloadResult;
		Address_UnloadResult = options.Address_UnloadResult;
		_lastSignalTime = _timeProvider.GetUtcNow();
	}

	public AddrInfo? Address_Acq { get; }

	public AddrInfo? Address_Unload { get; }

	public AddrInfo? Address_UnloadCode { get; }

	public AddrInfo? Address_UnloadQty { get; }

	public bool IsReset { get; set; }

	public int FoolProofTime { get; set; }

	public int DeviceID { get; set; }

	public EScanType ScanType { get; set; }

	public int CodeLength { get; set; }

	public bool IsSendResult { get; set; }

	public AddrInfo? Address_Result { get; }

	public bool IsSendData { get; set; }

	public AddrInfo? Address_Data { get; }

	public bool IsSendQty { get; set; }

	public AddrInfo? Address_Qty { get; }

	public bool IsSendUnloadResult { get; set; }

	public AddrInfo? Address_UnloadResult { get; }

	public event Action<ScanSignalData>? ScanSignalReceived;

	public event Action<EquipUnloadData>? UnloadSignalReceived;

	protected override async ValueTask<bool> ExecuteCoreAsync(
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		var ret = true;

		if (IsConfigured(Address_Acq))
		{
			var readResult = await _client
				.ReadAsync(Address_Acq!, cancellationToken)
				.ConfigureAwait(false);
			var flag = readResult.Succeeded;

			if (flag
				&& readResult.Values.Length > 0
				&& readResult.Values[0] is int state)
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
					if ((now - _lastSignalTime).TotalMilliseconds
						> FoolProofTime)
					{
						_lastSignalTime = now;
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

		if (IsConfigured(Address_Unload))
		{
			var readResult = await _client
				.ReadAsync(Address_Unload!, cancellationToken)
				.ConfigureAwait(false);
			var flag = readResult.Succeeded;

			if (flag
				&& readResult.Values.Length > 0
				&& readResult.Values[0] is int state)
			{
				if (state == 1)
				{
					if (IsReset)
					{
						flag = await _client
							.WriteAsync(
								Address_Unload!,
								"0",
								cancellationToken)
							.ConfigureAwait(false);
					}

					var codeResult = await _client
						.ReadAsync(
							Address_UnloadCode
								?? throw new InvalidOperationException(
									"扫码信号下料条码地址不能为空。"),
							cancellationToken)
						.ConfigureAwait(false);
					var qtyResult = await _client
						.ReadAsync(
							Address_UnloadQty
								?? throw new InvalidOperationException(
									"扫码信号下料余量地址不能为空。"),
							cancellationToken)
						.ConfigureAwait(false);
					flag = qtyResult.Succeeded
						&& codeResult.Succeeded;

					if (flag
						&& codeResult.Values.Length > 0
						&& qtyResult.Values.Length > 0)
					{
						UnloadSignalReceived?.Invoke(
							new EquipUnloadData(
								0,
								DateTime.Now,
								codeResult.Values[0].ToString()!,
								(
									double.Parse(
										qtyResult.Values[0].ToString()!)
									/ 100.0
								).ToString(),
								ScanType));
					}
				}

				ret = flag && ret;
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
			if (IsSendData
				&& !string.IsNullOrEmpty(result)
				&& result == "1")
			{
				if (Address_Data is not null
					&& data.Length >= 2)
				{
					ret = await _client
						.WriteAsync(
							Address_Data,
							data[0],
							cancellationToken)
						.ConfigureAwait(false);
				}
				else
				{
					ret = false;
				}
			}

			if (IsSendQty
				&& ret
				&& !string.IsNullOrEmpty(result)
				&& result == "1")
			{
				if (Address_Qty is not null
					&& data.Length >= 2)
				{
					ret = await _client
						.WriteAsync(
							Address_Qty,
							data[1],
							cancellationToken)
						.ConfigureAwait(false);
				}
				else
				{
					ret = false;
				}
			}

			if (IsSendResult && ret)
			{
				if (Address_Result is not null
					&& !string.IsNullOrEmpty(result))
				{
					ret = await _client
						.WriteAsync(
							Address_Result,
							result,
							cancellationToken)
						.ConfigureAwait(false);
				}
				else
				{
					ret = false;
				}
			}
		}
		else if (IsSendUnloadResult)
		{
			if (Address_UnloadResult is not null
				&& !string.IsNullOrEmpty(
					Address_UnloadResult.AddrLabel)
				&& !string.IsNullOrEmpty(result))
			{
				ret = await _client
					.WriteAsync(
						Address_UnloadResult,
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

	private static bool IsConfigured(AddrInfo? address)
		=> address is not null
			&& !string.IsNullOrEmpty(address.AddrLabel);
}

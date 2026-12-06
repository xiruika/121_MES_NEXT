using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 迁移旧 <c>ComModule.ComUnit_CodeReplace</c> 的 PLC 读取和替换请求发布。
/// CSV 改写、正式数据落盘、MES 出站和统计归 T-01 后续决策。
/// </summary>
public sealed class ComUnit_CodeReplace : ComUnit
{
	private readonly IPlcClient _client;

	private readonly TimeProvider _timeProvider;

	public ComUnit_CodeReplace(
		IPlcClient client,
		ComUnit_CodeReplaceOptions options,
		TimeProvider? timeProvider = null)
		: base(
			options?.Key ?? throw new ArgumentNullException(nameof(options)),
			options.Name,
			new[]
			{
				new ComUnitAddressConfiguration(
					nameof(Addr_TriggerReadData),
					options.Addr_TriggerReadData?.AddrLabel,
					ComUnitAddressAccess.ReadWrite),
				new ComUnitAddressConfiguration(
					nameof(Addr_ReadCodeData),
					options.Addr_ReadCodeData?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Addr_ReadNumData),
					options.Addr_ReadNumData?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Addr_CodeScanTime),
					options.Addr_CodeScanTime?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Addr_MaterialCode),
					options.Addr_MaterialCode?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Addr_MaterialUseQty),
					options.Addr_MaterialUseQty?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Addr_MaterialUseUp),
					options.Addr_MaterialUseUp?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Addr_BatteryNGType),
					options.Addr_BatteryNGType?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Addr_ReadFinish),
					options.Addr_ReadFinish?.AddrLabel,
					ComUnitAddressAccess.Write)
			})
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		_client = client;
		_timeProvider = timeProvider ?? TimeProvider.System;
		Addr_TriggerReadData = options.Addr_TriggerReadData;
		Addr_ReadCodeData = options.Addr_ReadCodeData;
		Addr_ReadNumData = options.Addr_ReadNumData;
		Addr_CodeScanTime = options.Addr_CodeScanTime;
		Addr_MaterialCode = options.Addr_MaterialCode;
		Addr_MaterialUseQty = options.Addr_MaterialUseQty;
		Addr_MaterialUseUp = options.Addr_MaterialUseUp;
		Addr_BatteryNGType = options.Addr_BatteryNGType;
		Addr_ReadFinish = options.Addr_ReadFinish;
		IsReset = options.IsReset;
	}

	public AddrInfo? Addr_TriggerReadData { get; }

	public AddrInfo? Addr_ReadCodeData { get; }

	public AddrInfo? Addr_ReadNumData { get; }

	public AddrInfo? Addr_CodeScanTime { get; }

	public AddrInfo? Addr_MaterialCode { get; }

	public AddrInfo? Addr_MaterialUseQty { get; }

	public AddrInfo? Addr_MaterialUseUp { get; }

	public AddrInfo? Addr_BatteryNGType { get; }

	public AddrInfo? Addr_ReadFinish { get; }

	public bool IsReset { get; set; }

	public event Action<CodeReplaceReceivedData>? CodeReplaceReceived;

	protected override async ValueTask<bool> ExecuteCoreAsync(
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (!IsConfigured(Addr_TriggerReadData)
			|| !IsConfigured(Addr_ReadCodeData)
			|| !IsConfigured(Addr_ReadNumData))
		{
			return false;
		}

		var triggerResult = await _client
			.ReadAsync(Addr_TriggerReadData!, cancellationToken)
			.ConfigureAwait(false);
		if (!triggerResult.Succeeded
			|| triggerResult.Values.Length == 0
			|| triggerResult.Values[0] is not int flag)
		{
			return false;
		}

		if (flag != 1)
		{
			return true;
		}

		var ret = true;
		if (IsReset)
		{
			ret = await _client
				.WriteAsync(
					Addr_TriggerReadData!,
					"0",
					cancellationToken)
				.ConfigureAwait(false);
		}

		var codeResult = new PlcReadResult(false);
		if (ret)
		{
			codeResult = await _client
				.ReadAsync(Addr_ReadCodeData!, cancellationToken)
				.ConfigureAwait(false);
			ret = codeResult.Succeeded;
		}

		var numResult = new PlcReadResult(false);
		if (ret)
		{
			numResult = await _client
				.ReadAsync(Addr_ReadNumData!, cancellationToken)
				.ConfigureAwait(false);
			ret = numResult.Succeeded;
		}

		var scanTimeResult = new PlcReadResult(false);
		var materialCodeResult = new PlcReadResult(false);
		var materialQtyResult = new PlcReadResult(false);
		var materialUseUpResult = new PlcReadResult(false);
		var batteryNgTypeResult = new PlcReadResult(false);
		var hasExtendedAddresses =
			IsConfigured(Addr_CodeScanTime)
			&& IsConfigured(Addr_MaterialCode)
			&& IsConfigured(Addr_MaterialUseQty)
			&& IsConfigured(Addr_MaterialUseUp)
			&& IsConfigured(Addr_BatteryNGType);

		if (ret && hasExtendedAddresses)
		{
			scanTimeResult = await _client
				.ReadAsync(Addr_CodeScanTime!, cancellationToken)
				.ConfigureAwait(false);
			ret = scanTimeResult.Succeeded;
		}

		if (ret && hasExtendedAddresses)
		{
			materialCodeResult = await _client
				.ReadAsync(Addr_MaterialCode!, cancellationToken)
				.ConfigureAwait(false);
			ret = materialCodeResult.Succeeded;
		}

		if (ret && hasExtendedAddresses)
		{
			materialQtyResult = await _client
				.ReadAsync(Addr_MaterialUseQty!, cancellationToken)
				.ConfigureAwait(false);
			ret = materialQtyResult.Succeeded;
		}

		if (ret && hasExtendedAddresses)
		{
			materialUseUpResult = await _client
				.ReadAsync(Addr_MaterialUseUp!, cancellationToken)
				.ConfigureAwait(false);
			ret = materialUseUpResult.Succeeded;
		}

		if (ret && hasExtendedAddresses)
		{
			batteryNgTypeResult = await _client
				.ReadAsync(Addr_BatteryNGType!, cancellationToken)
				.ConfigureAwait(false);
			ret = batteryNgTypeResult.Succeeded;
		}

		if (ret
			&& codeResult.Values.Length > 0
			&& numResult.Values.Length > 0)
		{
			var batteryCode = codeResult.Values[0].ToString()!;
			var batteryNum = numResult.Values[0].ToString()!;
			string? codeScanTime = null;
			string[]? materialCode = null;
			string[]? materialUseQty = null;
			string[]? materialUseUp = null;
			string? batteryNgType = null;

			if (scanTimeResult.Values.Length > 0
				&& materialCodeResult.Values.Length > 0
				&& materialQtyResult.Values.Length > 0
				&& materialUseUpResult.Values.Length > 0
				&& batteryNgTypeResult.Values.Length > 0)
			{
				codeScanTime =
					scanTimeResult.Values[0].ToString();
				batteryNgType =
					batteryNgTypeResult.Values[0].ToString();

				if (materialCodeResult.Values.Length
						== materialQtyResult.Values.Length
					&& materialCodeResult.Values.Length
						== materialUseUpResult.Values.Length)
				{
					var materialCodes = new List<string>();
					var materialQtys = new List<string>();
					var materialUseUps = new List<string>();
					for (var index = 0;
						index < materialCodeResult.Values.Length;
						index++)
					{
						var code = materialCodeResult.Values[index]
							.ToString()!;
						var useUp = materialUseUpResult.Values[index]
							.ToString()!;
						var useQty = materialQtyResult.Values[index]
							.ToString()!;
						if (!string.IsNullOrEmpty(code)
							&& !string.IsNullOrEmpty(useUp)
							&& double.TryParse(
								useQty,
								out var quantity))
						{
							materialCodes.Add(code);
							materialQtys.Add(
								(quantity / 100.0).ToString());
							materialUseUps.Add(useUp);
						}
					}

					materialCode = materialCodes.ToArray();
					materialUseQty = materialQtys.ToArray();
					materialUseUp = materialUseUps.ToArray();
				}
			}

			CodeReplaceReceived?.Invoke(
				new CodeReplaceReceivedData(
					_timeProvider.GetLocalNow().DateTime,
					batteryCode,
					batteryNum,
					codeScanTime,
					materialCode,
					materialUseQty,
					materialUseUp,
					batteryNgType));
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
		if (IsConfigured(Addr_ReadFinish)
			&& !string.IsNullOrEmpty(result))
		{
			ret = await _client
				.WriteAsync(
					Addr_ReadFinish!,
					result,
					cancellationToken)
				.ConfigureAwait(false);
		}

		return ret;
	}

	private static bool IsConfigured(AddrInfo? address)
		=> address is not null
			&& !string.IsNullOrEmpty(address.AddrLabel);
}

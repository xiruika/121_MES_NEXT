using System;
using System.Threading;
using System.Threading.Tasks;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 迁移旧 <c>ComModule.ComUnit_UnloadReport</c> 的下料读取和结果回写。
/// 旧现场配置没有该实例，真实地址保持未确认。
/// </summary>
public sealed class ComUnit_UnloadReport : ComUnit
{
	private readonly IPlcClient _client;

	private readonly TimeProvider _timeProvider;

	public ComUnit_UnloadReport(
		IPlcClient client,
		ComUnit_UnloadReportOptions options,
		TimeProvider? timeProvider = null)
		: base(
			options?.Key ?? throw new ArgumentNullException(nameof(options)),
			options.Name,
			new[]
			{
				new ComUnitAddressConfiguration(
					nameof(Address_Unload),
					options.Address_Unload?.AddrLabel,
					ComUnitAddressAccess.ReadWrite),
				new ComUnitAddressConfiguration(
					nameof(Address_Code),
					options.Address_Code?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Address_Qty),
					options.Address_Qty?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Address_FeedType),
					options.Address_FeedType?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Address_UnloadResult),
					options.Address_UnloadResult?.AddrLabel,
					ComUnitAddressAccess.Write)
			})
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		_client = client;
		_timeProvider = timeProvider ?? TimeProvider.System;
		Address_Unload = options.Address_Unload;
		Address_Code = options.Address_Code;
		Address_Qty = options.Address_Qty;
		Address_FeedType = options.Address_FeedType;
		IsResetUnload = options.IsResetUnload;
		IsSendUnloadResult = options.IsSendUnloadResult;
		Address_UnloadResult = options.Address_UnloadResult;
	}

	public AddrInfo? Address_Unload { get; }

	public AddrInfo? Address_Code { get; }

	public AddrInfo? Address_Qty { get; }

	public AddrInfo? Address_FeedType { get; }

	public bool IsResetUnload { get; set; }

	public bool IsSendUnloadResult { get; set; }

	public AddrInfo? Address_UnloadResult { get; }

	public event Action<EquipUnloadData>? UnloadSignalReceived;

	protected override async ValueTask<bool> ExecuteCoreAsync(
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		var ret = true;
		if (!IsConfigured(Address_Unload))
		{
			return ret;
		}

		var value = await _client
			.ReadAsync(Address_Unload!, cancellationToken)
			.ConfigureAwait(false);
		var flag = value.Succeeded;
		if (flag
			&& value.Values.Length > 0
			&& value.Values[0] is int state)
		{
			if (state == 1)
			{
				if (IsResetUnload)
				{
					await _client
						.WriteAsync(
							Address_Unload!,
							"0",
							cancellationToken)
						.ConfigureAwait(false);
				}

				if (!IsConfigured(Address_Code)
					|| !IsConfigured(Address_Qty)
					|| !IsConfigured(Address_FeedType))
				{
					flag = false;
				}
				else
				{
					var codeResult = await _client
						.ReadAsync(
							Address_Code!,
							cancellationToken)
						.ConfigureAwait(false);
					var qtyResult = await _client
						.ReadAsync(
							Address_Qty!,
							cancellationToken)
						.ConfigureAwait(false);
					var feedTypeResult = await _client
						.ReadAsync(
							Address_FeedType!,
							cancellationToken)
						.ConfigureAwait(false);
					flag = feedTypeResult.Succeeded
						&& qtyResult.Succeeded
						&& codeResult.Succeeded;

					if (flag
						&& codeResult.Values.Length > 0
						&& qtyResult.Values.Length > 0
						&& feedTypeResult.Values.Length > 0)
					{
						var unloadData = new EquipUnloadData(
							0,
							_timeProvider.GetLocalNow().DateTime,
							codeResult.Values[0].ToString()!,
							qtyResult.Values[0].ToString()!,
							(EScanType)int.Parse(
								feedTypeResult.Values[0]
									.ToString()!));
						UnloadSignalReceived?.Invoke(unloadData);
					}
				}
			}

			ret = flag;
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
		if (IsSendUnloadResult)
		{
			if (IsConfigured(Address_UnloadResult)
				&& !string.IsNullOrEmpty(result))
			{
				ret = await _client
					.WriteAsync(
						Address_UnloadResult!,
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

using System;
using System.Threading;
using System.Threading.Tasks;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 迁移旧 <c>ComModule.ComUnit_CompRemoval</c> 的下机读取和结果回写。
/// 旧现场配置没有该实例，真实地址保持未确认。
/// </summary>
public sealed class ComUnit_CompRemoval : ComUnit
{
	private readonly IPlcClient _client;

	private readonly TimeProvider _timeProvider;

	public ComUnit_CompRemoval(
		IPlcClient client,
		ComUnit_CompRemovalOptions options,
		TimeProvider? timeProvider = null)
		: base(
			options?.Key ?? throw new ArgumentNullException(nameof(options)),
			options.Name,
			new[]
			{
				new ComUnitAddressConfiguration(
					nameof(Address_Removal),
					options.Address_Removal?.AddrLabel,
					ComUnitAddressAccess.ReadWrite),
				new ComUnitAddressConfiguration(
					nameof(Address_Code),
					options.Address_Code?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Address_State),
					options.Address_State?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Address_FeedType),
					options.Address_FeedType?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Address_RemovalResult),
					options.Address_RemovalResult?.AddrLabel,
					ComUnitAddressAccess.Write)
			})
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		_client = client;
		_timeProvider = timeProvider ?? TimeProvider.System;
		Address_Removal = options.Address_Removal;
		Address_Code = options.Address_Code;
		Address_State = options.Address_State;
		Address_FeedType = options.Address_FeedType;
		IsResetRemoval = options.IsResetRemoval;
		IsSendRemovalResult = options.IsSendRemovalResult;
		Address_RemovalResult = options.Address_RemovalResult;
	}

	public AddrInfo? Address_Removal { get; }

	public AddrInfo? Address_Code { get; }

	public AddrInfo? Address_State { get; }

	public AddrInfo? Address_FeedType { get; }

	public bool IsResetRemoval { get; set; }

	public bool IsSendRemovalResult { get; set; }

	public AddrInfo? Address_RemovalResult { get; }

	public event Action<EquipUnloadData>? UnloadSignalReceived;

	protected override async ValueTask<bool> ExecuteCoreAsync(
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		var ret = true;
		if (!IsConfigured(Address_Removal))
		{
			return ret;
		}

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
				if (IsResetRemoval)
				{
					await _client
						.WriteAsync(
							Address_Removal!,
							"0",
							cancellationToken)
						.ConfigureAwait(false);
				}

				if (!IsConfigured(Address_Code)
					|| !IsConfigured(Address_State)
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
					var stateResult = await _client
						.ReadAsync(
							Address_State!,
							cancellationToken)
						.ConfigureAwait(false);
					var feedTypeResult = await _client
						.ReadAsync(
							Address_FeedType!,
							cancellationToken)
						.ConfigureAwait(false);
					flag = feedTypeResult.Succeeded
						&& stateResult.Succeeded
						&& codeResult.Succeeded;

					if (flag
						&& codeResult.Values.Length > 0
						&& stateResult.Values.Length > 0
						&& feedTypeResult.Values.Length > 0)
					{
						var unloadData = new EquipUnloadData(
							1,
							_timeProvider.GetLocalNow().DateTime,
							codeResult.Values[0].ToString()!,
							stateResult.Values[0].ToString()!,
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
		if (IsSendRemovalResult)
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

	private static bool IsConfigured(AddrInfo? address)
		=> address is not null
			&& !string.IsNullOrEmpty(address.AddrLabel);
}

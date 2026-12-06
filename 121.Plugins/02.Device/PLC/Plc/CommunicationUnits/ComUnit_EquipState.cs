using System;
using System.Threading;
using System.Threading.Tasks;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 周期读取 PLC 设备状态，仅在整数状态变化时发布事件。
/// </summary>
public sealed class ComUnit_EquipState : ComUnit
{
	private readonly IPlcClient _client;

	private readonly TimeProvider _timeProvider;

	private int? _equipState;

	public ComUnit_EquipState(
		IPlcClient client,
		ComUnit_EquipStateOptions options,
		TimeProvider? timeProvider = null)
		: base(
			options?.Key ?? throw new ArgumentNullException(nameof(options)),
			options.Name,
			new[]
			{
				new ComUnitAddressConfiguration(
					nameof(Addr_EquipState),
					options.Addr_EquipState?.AddrLabel,
					ComUnitAddressAccess.Read)
			})
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		_client = client;
		_timeProvider = timeProvider ?? TimeProvider.System;
		Addr_EquipState = options.Addr_EquipState;
		_equipState = options.InitialState;
	}

	public AddrInfo? Addr_EquipState { get; }

	public int? EquipState => _equipState;

	public event Action<EquipStateChangedData>? EquipStateChanged;

	protected override async ValueTask<bool> ExecuteCoreAsync(
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (!IsConfigured(Addr_EquipState))
		{
			return false;
		}

		var readResult = await _client
			.ReadAsync(Addr_EquipState!, cancellationToken)
			.ConfigureAwait(false);

		if (!readResult.Succeeded
			|| readResult.Values.Length == 0
			|| readResult.Values[0] is not int state)
		{
			return false;
		}

		if (_equipState != state)
		{
			var previousState = _equipState;
			_equipState = state;
			EquipStateChanged?.Invoke(
				new EquipStateChangedData(
					previousState,
					state,
					_timeProvider.GetUtcNow()));
		}

		return true;
	}

	protected override ValueTask<bool> WriteCoreAsync(
		string result,
		string[]? data,
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		return ValueTask.FromResult(false);
	}

	private static bool IsConfigured(AddrInfo? address)
		=> address is not null
			&& !string.IsNullOrEmpty(address.AddrLabel);
}

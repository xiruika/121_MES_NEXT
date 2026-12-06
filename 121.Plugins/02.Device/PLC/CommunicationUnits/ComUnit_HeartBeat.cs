using System;
using System.Threading;
using System.Threading.Tasks;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 按旧实现从 CCD 向 PLC 周期写入心跳值 <c>1</c>。
/// </summary>
public sealed class ComUnit_HeartBeat : ComUnit
{
	private readonly IPlcClient _client;

	private readonly TimeProvider _timeProvider;

	private DateTimeOffset _lastWriteTime;

	public ComUnit_HeartBeat(
		IPlcClient client,
		ComUnit_HeartBeatOptions options,
		TimeProvider? timeProvider = null)
		: base(
			options?.Key ?? throw new ArgumentNullException(nameof(options)),
			options.Name,
			new[]
			{
				new ComUnitAddressConfiguration(
					nameof(Address_Send),
					options.Address_Send?.AddrLabel,
					ComUnitAddressAccess.Write)
			})
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		_client = client;
		_timeProvider = timeProvider ?? TimeProvider.System;
		Address_Send = options.Address_Send;
		CycleTime = options.CycleTime;
		_lastWriteTime = _timeProvider.GetUtcNow();
	}

	public AddrInfo? Address_Send { get; }

	public int CycleTime { get; set; }

	protected override async ValueTask<bool> ExecuteCoreAsync(
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (Address_Send is null)
		{
			return false;
		}

		var now = _timeProvider.GetUtcNow();
		if ((now - _lastWriteTime).TotalMilliseconds
			> CycleTime)
		{
			_lastWriteTime = now;
			return await _client
				.WriteAsync(Address_Send, "1", cancellationToken)
				.ConfigureAwait(false);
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
}

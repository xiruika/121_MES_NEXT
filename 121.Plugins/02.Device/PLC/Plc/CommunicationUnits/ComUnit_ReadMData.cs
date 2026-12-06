using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 迁移旧 <c>ComModule.ComUnit_ReadMData</c> 的数组读取、
/// 数据合并、类型转换和特殊复位值 <c>2</c>。
/// </summary>
public sealed class ComUnit_ReadMData : ComUnit
{
	private readonly IPlcClient _client;

	private readonly TimeProvider _timeProvider;

	public ComUnit_ReadMData(
		IPlcClient client,
		ComUnit_ReadMDataOptions options,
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
					nameof(Addr_ReadIntData),
					options.Addr_ReadIntData?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Addr_ReadStrData),
					options.Addr_ReadStrData?.AddrLabel,
					ComUnitAddressAccess.Read)
			})
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		_client = client;
		_timeProvider = timeProvider ?? TimeProvider.System;
		Addr_TriggerReadData = options.Addr_TriggerReadData;
		Addr_ReadIntData = options.Addr_ReadIntData;
		Addr_ReadStrData = options.Addr_ReadStrData;
		DataType = options.DataType;
		IsReset = options.IsReset;
		MachineNo = options.MachineNo;
		MachineNoProvider = options.MachineNoProvider;
	}

	public AddrInfo? Addr_TriggerReadData { get; }

	public AddrInfo? Addr_ReadIntData { get; }

	public AddrInfo? Addr_ReadStrData { get; }

	public EMDataType DataType { get; set; }

	public bool IsReset { get; set; }

	/// <summary>
	/// MES 报文设备编号。运行时可通过 <see cref="MachineNoProvider"/>
	/// 读取当前 MES 配置；不得使用本地 <c>PublicVar.MachineNo</c>。
	/// </summary>
	public string MachineNo { get; set; }

	public Func<string>? MachineNoProvider { get; set; }

	public event Action<ReadMDataReceivedData>? MDataReceived;

	protected override async ValueTask<bool> ExecuteCoreAsync(
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (!IsConfigured(Addr_TriggerReadData)
			|| !IsConfigured(Addr_ReadIntData)
			|| !IsConfigured(Addr_ReadStrData))
		{
			return false;
		}

		var triggerResult = await _client
			.ReadAsync(
				Addr_TriggerReadData!,
				cancellationToken)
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
		var intResult = await _client
			.ReadAsync(Addr_ReadIntData!, cancellationToken)
			.ConfigureAwait(false);
		ret = intResult.Succeeded;

		var stringResult = new PlcReadResult(false);
		if (ret)
		{
			stringResult = await _client
				.ReadAsync(Addr_ReadStrData!, cancellationToken)
				.ConfigureAwait(false);
			ret = stringResult.Succeeded;
		}

		if (ret
			&& intResult.Values.Length > 0
			&& stringResult.Values.Length > 0)
		{
			var values = stringResult.Values
				.Concat(intResult.Values)
				.Select(static value => value.ToString()!)
				.ToArray();
			values[0] = MachineNoProvider?.Invoke()
				?? MachineNo;

			var convertedData = LegacyReadMDataConverter.Convert(
				DataType,
				values);
			if (convertedData is null)
			{
				ret = false;
			}
			else
			{
				MDataReceived?.Invoke(
					new ReadMDataReceivedData(
						_timeProvider.GetUtcNow(),
						DataType,
						values,
						convertedData));
			}
		}

		if (IsReset)
		{
			var resetSucceeded = await _client
				.WriteAsync(
					Addr_TriggerReadData!,
					"2",
					cancellationToken)
				.ConfigureAwait(false);
			ret = resetSucceeded && ret;
		}

		return ret;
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

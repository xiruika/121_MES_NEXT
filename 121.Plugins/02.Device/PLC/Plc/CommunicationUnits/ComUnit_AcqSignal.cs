using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 迁移旧 <c>ComModule.ComUnit_AcqSignal</c> 的触发、复位和响应写回语义。
/// </summary>
public sealed class ComUnit_AcqSignal : ComUnit
{
	private readonly IPlcClient _client;

	private int[] _indexArr = Array.Empty<int>();

	private string _dataProcessMode = string.Empty;

	public ComUnit_AcqSignal(
		IPlcClient client,
		ComUnit_AcqSignalOptions options)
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
					nameof(Address_Result),
					options.Address_Result?.AddrLabel,
					ComUnitAddressAccess.Write),
				new ComUnitAddressConfiguration(
					nameof(Address_Data),
					options.Address_Data?.AddrLabel,
					ComUnitAddressAccess.Write)
			})
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		_client = client;
		Address_Acq = options.Address_Acq;
		IsReset = options.IsReset;
		DeviceID = options.DeviceID;
		OrderID = options.OrderID;
		IsSendResult = options.IsSendResult;
		Address_Result = options.Address_Result;
		DataLength = options.DataLength;
		IsSendData = options.IsSendData;
		Address_Data = options.Address_Data;
		IsDataProcess = options.IsDataProcess;
		DataProcessMode = options.DataProcessMode;
	}

	public AddrInfo? Address_Acq { get; }

	public bool IsReset { get; set; }

	public int DeviceID { get; set; }

	public int OrderID { get; set; }

	public bool IsSendResult { get; set; }

	public AddrInfo? Address_Result { get; }

	public int DataLength { get; set; }

	public bool IsSendData { get; set; }

	public AddrInfo? Address_Data { get; }

	public bool IsDataProcess { get; set; }

	public string DataProcessMode
	{
		get => _dataProcessMode;
		set
		{
			_dataProcessMode = value ?? string.Empty;
			try
			{
				_indexArr = _dataProcessMode
					.Split(',')
					.Select(int.Parse)
					.ToArray();
			}
			catch
			{
				_indexArr = Array.Empty<int>();
			}
		}
	}

	public event Action<AcqSignalData>? OrderInfoReceived;

	protected override async ValueTask<bool> ExecuteCoreAsync(
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (Address_Acq is null)
		{
			return false;
		}

		var ret = false;
		var readResult = await _client
			.ReadAsync(Address_Acq, cancellationToken)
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
							Address_Acq,
							"0",
							cancellationToken)
						.ConfigureAwait(false);
				}

				OrderInfoReceived?.Invoke(
					new AcqSignalData(DeviceID, OrderID));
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

		if (IsSendData
			&& !string.IsNullOrEmpty(result)
			&& result == "1")
		{
			if (Address_Data is not null
				&& data is { Length: >= 1 })
			{
				if (IsDataProcess && _indexArr.Length > 0)
				{
					var dataArray = data[0].Split(',');
					if (dataArray.Length > _indexArr.Max())
					{
						var sendData = dataArray[_indexArr[0]];
						for (var index = 1;
							index < _indexArr.Length;
							index++)
						{
							sendData += ","
								+ dataArray[_indexArr[index]];
						}

						ret = await _client
							.WriteAsync(
								Address_Data,
								sendData,
								cancellationToken)
							.ConfigureAwait(false);
					}
					else
					{
						ret = false;
					}
				}
				else
				{
					ret = await _client
						.WriteAsync(
							Address_Data,
							data[0].Replace(";", ","),
							cancellationToken)
						.ConfigureAwait(false);

					if (DataLength != -1
						&& data[0].Length != DataLength)
					{
						result = "2";
					}
				}
			}
			else
			{
				ret = false;
			}
		}

		if (!ret)
		{
			result = "2";
		}

		if (IsSendResult)
		{
			if (Address_Result is not null
				&& !string.IsNullOrEmpty(result))
			{
				var resultWriteSucceeded = await _client
					.WriteAsync(
						Address_Result,
						result,
						cancellationToken)
					.ConfigureAwait(false);
				ret = resultWriteSucceeded && ret;
			}
			else
			{
				ret = false;
			}
		}

		return ret;
	}
}

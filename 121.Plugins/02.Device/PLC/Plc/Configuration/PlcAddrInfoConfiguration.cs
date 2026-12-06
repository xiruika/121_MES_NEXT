using System.Text.Json;
using System.Text.Json.Serialization;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 可持久化的 OMRON EIP 地址配置。
/// </summary>
public sealed class PlcAddrInfoConfiguration
{
	public required string? AddrLabel { get; init; }

	public required char SplitChar { get; init; }

	public required Param_OMRON_EIP.EStorageType StorageType
	{
		get;
		init;
	}

	public required Param_OMRON_EIP.EDataType DataType { get; init; }

	public required int AddressType { get; init; }

	public required int LabelIndex { get; init; }

	public required int LabelLength { get; init; }

	public required List<string[]>? LabelList { get; init; }

	public AddrInfo_OMRON_EIP ToAddrInfo()
	{
		return new AddrInfo_OMRON_EIP
		{
			AddrLabel = AddrLabel,
			SplitChar = SplitChar,
			StorageType = StorageType,
			DataType = DataType,
			AddressType = AddressType,
			LabelIndex = LabelIndex,
			LabelLength = LabelLength,
			LabelList = LabelList?
				.Select(group => group.ToArray())
				.ToList()
		};
	}

	public static PlcAddrInfoConfiguration FromAddrInfo(
		AddrInfo address)
	{
		ArgumentNullException.ThrowIfNull(address);
		if (address is not AddrInfo_OMRON_EIP omronAddress)
		{
			throw new ArgumentException(
				"PLC 地址必须是 PLC.AddrInfo_OMRON_EIP，"
				+ "否则无法保留 LabelList、数据类型和分组信息。",
				nameof(address));
		}

		return new PlcAddrInfoConfiguration
		{
			AddrLabel = omronAddress.AddrLabel,
			SplitChar = omronAddress.SplitChar,
			StorageType = omronAddress.StorageType,
			DataType = omronAddress.DataType,
			AddressType = omronAddress.AddressType,
			LabelIndex = omronAddress.LabelIndex,
			LabelLength = omronAddress.LabelLength,
			LabelList = omronAddress.LabelList?
				.Select(group => group.ToArray())
				.ToList()
		};
	}
}

/// <summary>
/// 以具体 OMRON EIP 类型保存和恢复旧 PLC 地址对象。
/// </summary>
public sealed class PlcAddrInfoJsonConverter : JsonConverter<AddrInfo>
{
	public override AddrInfo? Read(
		ref Utf8JsonReader reader,
		Type typeToConvert,
		JsonSerializerOptions options)
	{
		var configuration =
			JsonSerializer.Deserialize<PlcAddrInfoConfiguration>(
				ref reader,
				options)
			?? throw new JsonException("PLC 地址配置不能为 null。");

		return configuration.ToAddrInfo();
	}

	public override void Write(
		Utf8JsonWriter writer,
		AddrInfo value,
		JsonSerializerOptions options)
	{
		ArgumentNullException.ThrowIfNull(writer);
		ArgumentNullException.ThrowIfNull(value);

		var configuration =
			PlcAddrInfoConfiguration.FromAddrInfo(value);
		JsonSerializer.Serialize(writer, configuration, options);
	}
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// PLC 插件的完整持久化配置。
/// </summary>
public sealed class PlcPluginOptions
{
	public bool IsEnabled { get; init; } = true;

	public PlcSignalPortOptions? SignalPort { get; init; }

	public PlcMesPortOptions? MesPort { get; init; }

	public void Validate()
	{
		if (!IsEnabled)
		{
			return;
		}

		if (SignalPort is null)
		{
			throw new ArgumentException(
				"启用 PLC 插件时必须配置 SignalPort。",
				nameof(SignalPort));
		}

		if (MesPort is null)
		{
			throw new ArgumentException(
				"启用 PLC 插件时必须配置 MesPort。",
				nameof(MesPort));
		}

		var keys = new HashSet<string>(StringComparer.Ordinal);
		SignalPort.Validate(keys);
		MesPort.Validate(keys);
	}
}

/// <summary>
/// Signal 端口的连接设置和通讯单元实例。
/// </summary>
public sealed class PlcSignalPortOptions
{
	public required PlcPortOptions PortOptions { get; init; }

	public required ComUnit_HeartBeatOptions HeartBeat { get; init; }

	public required ComUnit_AcqSignalOptions AcqSignal { get; init; }

	public List<ComUnit_ScanSignalOptions> ScanSignals { get; init; } = [];

	public required ComUnit_LimitVerifyOptions LimitVerify { get; init; }

	public List<ComUnit_CompInstallOptions> CompInstalls { get; init; } = [];

	public required ComUnit_ObtainProcParOptions ObtainProcPar { get; init; }

	public void Validate()
		=> Validate(new HashSet<string>(StringComparer.Ordinal));

	internal void Validate(ISet<string> keys)
	{
		PlcConfigurationValidation.ValidatePort(
			PortOptions,
			PlcPortKind.Signal);

		PlcConfigurationValidation.AddSingletonKey(
			keys,
			HeartBeat,
			options => options.Key,
			nameof(HeartBeat));
		PlcConfigurationValidation.AddSingletonKey(
			keys,
			AcqSignal,
			options => options.Key,
			nameof(AcqSignal));
		PlcConfigurationValidation.AddCollectionKeys(
			keys,
			ScanSignals,
			options => options.Key,
			nameof(ScanSignals));
		PlcConfigurationValidation.AddSingletonKey(
			keys,
			LimitVerify,
			options => options.Key,
			nameof(LimitVerify));
		PlcConfigurationValidation.AddCollectionKeys(
			keys,
			CompInstalls,
			options => options.Key,
			nameof(CompInstalls));
		PlcConfigurationValidation.AddSingletonKey(
			keys,
			ObtainProcPar,
			options => options.Key,
			nameof(ObtainProcPar));
	}
}

/// <summary>
/// MES 端口的连接设置和通讯单元实例。
/// </summary>
public sealed class PlcMesPortOptions
{
	public required PlcPortOptions PortOptions { get; init; }

	public List<ComUnit_ReadMDataOptions> ReadMDatas { get; init; } = [];

	public required ComUnit_CodeReplaceOptions CodeReplace { get; init; }

	public required ComUnit_EquipStateOptions EquipState { get; init; }

	public void Validate()
		=> Validate(new HashSet<string>(StringComparer.Ordinal));

	internal void Validate(ISet<string> keys)
	{
		PlcConfigurationValidation.ValidatePort(
			PortOptions,
			PlcPortKind.Mes);

		PlcConfigurationValidation.AddCollectionKeys(
			keys,
			ReadMDatas,
			options => options.Key,
			nameof(ReadMDatas));
		PlcConfigurationValidation.AddSingletonKey(
			keys,
			CodeReplace,
			options => options.Key,
			nameof(CodeReplace));
		PlcConfigurationValidation.AddSingletonKey(
			keys,
			EquipState,
			options => options.Key,
			nameof(EquipState));
	}
}

internal static class PlcConfigurationValidation
{
	internal static void ValidatePort(
		PlcPortOptions? portOptions,
		PlcPortKind expectedKind)
	{
		ArgumentNullException.ThrowIfNull(portOptions);
		portOptions.Validate();
		if (portOptions.Kind != expectedKind)
		{
			throw new ArgumentException(
				$"PLC 配置中的端口类型必须是 {expectedKind}。",
				nameof(portOptions));
		}
	}

	internal static void AddSingletonKey<T>(
		ISet<string> keys,
		T? options,
		Func<T, string> keySelector,
		string unitName)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(options, unitName);
		AddKey(
			keys,
			keySelector(options),
			unitName);
	}

	internal static void AddCollectionKeys<T>(
		ISet<string> keys,
		IEnumerable<T>? optionsCollection,
		Func<T, string> keySelector,
		string collectionName)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(
			optionsCollection,
			collectionName);
		var index = 0;
		foreach (var options in optionsCollection)
		{
			var unitName = $"{collectionName}[{index}]";
			ArgumentNullException.ThrowIfNull(options, unitName);
			AddKey(
				keys,
				keySelector(options),
				unitName);
			index++;
		}
	}

	private static void AddKey(
		ISet<string> keys,
		string key,
		string unitName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(
			key,
			$"{unitName}.Key");
		if (!keys.Add(key))
		{
			throw new ArgumentException(
				$"PLC 端口通讯单元 Key 重复：'{key}'。",
				$"{unitName}.Key");
		}
	}
}

/// <summary>
/// 使用旧配置顺序生成稳定 Key；有设备或工位标识时应优先使用显式 Key。
/// </summary>
public static class PlcCommunicationUnitKey
{
	public static string FromOrder(
		PlcPortKind portKind,
		int order,
		string unitType)
	{
		if (!Enum.IsDefined(portKind))
		{
			throw new ArgumentOutOfRangeException(
				nameof(portKind),
				portKind,
				"PLC 端口用途无效。");
		}

		if (order < 0)
		{
			throw new ArgumentOutOfRangeException(
				nameof(order),
				"通讯单元顺序不能小于 0。");
		}

		ArgumentException.ThrowIfNullOrWhiteSpace(
			unitType,
			nameof(unitType));
		return $"{portKind.ToString().ToLowerInvariant()}."
			+ $"{order:D2}.{unitType.Trim()}";
	}
}

/// <summary>
/// PLC 配置的唯一 JSON 序列化入口。
/// </summary>
public static class PlcConfigurationJson
{
	public static JsonSerializerOptions CreateSerializerOptions()
	{
		var options = new JsonSerializerOptions(
			JsonSerializerDefaults.General)
		{
			AllowTrailingCommas = true,
			PropertyNameCaseInsensitive = true,
			ReadCommentHandling = JsonCommentHandling.Skip,
			WriteIndented = true
		};
		options.Converters.Add(new JsonStringEnumConverter());
		options.Converters.Add(new PlcAddrInfoJsonConverter());
		return options;
	}

	public static string Serialize(PlcPluginOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		options.Validate();
		return JsonSerializer.Serialize(options, CreateSerializerOptions());
	}

	public static PlcPluginOptions Deserialize(string json)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(json);
		var options = JsonSerializer.Deserialize<PlcPluginOptions>(
				json,
				CreateSerializerOptions())
			?? throw new JsonException("PLC 配置根对象不能为 null。");
		options.Validate();
		return options;
	}
}

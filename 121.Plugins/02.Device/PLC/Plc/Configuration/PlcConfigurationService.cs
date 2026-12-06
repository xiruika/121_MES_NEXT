using System.Net;
using System.Text.Json;
using Mes121.Contracts;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 表示 PLC 配置不存在、无法解析或校验失败。
/// </summary>
public sealed class PlcConfigurationLoadException : InvalidOperationException
{
	public PlcConfigurationLoadException(
		string message,
		IReadOnlyList<string> errors)
		: base(
			errors.Count == 0
				? message
				: message + Environment.NewLine
					+ string.Join(Environment.NewLine, errors))
	{
		Errors = errors.ToArray();
	}

	public IReadOnlyList<string> Errors { get; }
}

/// <summary>
/// 从宿主插件上下文读取 PLC 配置，并执行严格校验。
/// </summary>
public sealed class PlcConfigurationService
{
	public const string ConfigurationKey = "device.plc";

	private readonly IPluginContext _context;

	public PlcConfigurationService(IPluginContext context)
	{
		_context = context
			?? throw new ArgumentNullException(nameof(context));
	}

	public PlcPluginOptions Load()
	{
		string? json;
		try
		{
			json = _context.GetConfig(ConfigurationKey);
		}
		catch (Exception exception)
		{
			throw CreateFailure(
				$"读取 PLC 配置 '{ConfigurationKey}' 失败。",
				exception.Message);
		}

		if (string.IsNullOrWhiteSpace(json))
		{
			throw CreateFailure(
				$"PLC 配置 '{ConfigurationKey}' 不存在或为空。",
				$"配置键：{ConfigurationKey}");
		}

		JsonDocument document;
		try
		{
			document = JsonDocument.Parse(json);
		}
		catch (JsonException exception)
		{
			throw CreateFailure(
				$"PLC 配置 '{ConfigurationKey}' 的 JSON 格式错误。",
				$"第 {exception.LineNumber.GetValueOrDefault() + 1} 行，"
				+ $"第 {exception.BytePositionInLine.GetValueOrDefault() + 1} 字节："
				+ exception.Message);
		}

		using (document)
		{
			var errors = new List<string>();
			var enabled =
				PlcConfigurationSchemaValidator.Validate(
					document.RootElement,
					errors);
			if (errors.Count > 0)
			{
				throw CreateFailure(
					$"PLC 配置 '{ConfigurationKey}' 缺少必要字段或字段类型错误。",
					errors);
			}

			PlcPluginOptions options;
			try
			{
				options = JsonSerializer.Deserialize<PlcPluginOptions>(
						json,
						PlcConfigurationJson.CreateSerializerOptions())
					?? throw new JsonException("配置根对象为 null。");
			}
			catch (Exception exception)
			{
				throw CreateFailure(
					$"PLC 配置 '{ConfigurationKey}' 反序列化失败。",
					exception is JsonException jsonException
						? $"路径：{jsonException.Path ?? "$"}；"
							+ jsonException.Message
						: $"{exception.GetType().Name}：{exception.Message}");
			}

			if (enabled)
			{
				PlcConfigurationSemanticValidator.Validate(
					options,
					errors);
			}

			if (errors.Count > 0)
			{
				throw CreateFailure(
					$"PLC 配置 '{ConfigurationKey}' 校验失败。",
					errors);
			}

			return options;
		}
	}

	private static PlcConfigurationLoadException CreateFailure(
		string message,
		string error)
		=> CreateFailure(message, [error]);

	private static PlcConfigurationLoadException CreateFailure(
		string message,
		IReadOnlyList<string> errors)
		=> new(message, errors);
}

internal static class PlcConfigurationSchemaValidator
{
	private static readonly string[] HeartBeatAddressProperties =
	[
		"Address_Send"
	];

	private static readonly string[] AcqSignalAddressProperties =
	[
		"Address_Acq",
		"Address_Result",
		"Address_Data"
	];

	private static readonly string[] ScanSignalAddressProperties =
	[
		"Address_Acq",
		"Address_Unload",
		"Address_UnloadCode",
		"Address_UnloadQty",
		"Address_Result",
		"Address_Data",
		"Address_Qty",
		"Address_UnloadResult"
	];

	private static readonly string[] LimitVerifyAddressProperties =
	[
		"Address_Verify",
		"Address_Logout",
		"Address_UserID",
		"Address_Result",
		"Address_Limit",
		"Address_UserName"
	];

	private static readonly string[] CompInstallAddressProperties =
	[
		"Address_Acq",
		"Address_Install",
		"Address_ComponentCode",
		"Address_Removal",
		"Address_RemovalCode",
		"Address_RemovalState",
		"Address_RemovalQty",
		"Address_InstallResult",
		"Address_Data",
		"Address_MaxQty",
		"Address_AlertQty",
		"Address_UsedQty",
		"Address_RemovalResult"
	];

	private static readonly string[] ObtainProcParAddressProperties =
	[
		"Address_ObtainPar"
	];

	private static readonly string[] ReadMDataAddressProperties =
	[
		"Addr_TriggerReadData",
		"Addr_ReadIntData",
		"Addr_ReadStrData"
	];

	private static readonly string[] CodeReplaceAddressProperties =
	[
		"Addr_TriggerReadData",
		"Addr_ReadCodeData",
		"Addr_ReadNumData",
		"Addr_CodeScanTime",
		"Addr_MaterialCode",
		"Addr_MaterialUseQty",
		"Addr_MaterialUseUp",
		"Addr_BatteryNGType",
		"Addr_ReadFinish"
	];

	private static readonly string[] EquipStateAddressProperties =
	[
		"Addr_EquipState"
	];

	internal static bool Validate(
		JsonElement root,
		ICollection<string> errors)
	{
		if (root.ValueKind != JsonValueKind.Object)
		{
			errors.Add("$.：PLC 配置根节点必须是 JSON 对象。");
			return false;
		}

		var enabled = RequireBoolean(
			root,
			"IsEnabled",
			"$",
			errors);
		if (!enabled)
		{
			return false;
		}

		ValidateSignalPort(root, errors);
		ValidateMesPort(root, errors);
		return true;
	}

	private static void ValidateSignalPort(
		JsonElement root,
		ICollection<string> errors)
	{
		var portObject = RequireObject(
			root,
			"SignalPort",
			"$",
			errors);
		if (portObject is not { } port)
		{
			return;
		}

		const string portPath = "$.SignalPort";
		ValidatePortOptions(port, portPath, errors);
		ValidateUnitObject(
			port,
			"HeartBeat",
			portPath,
			HeartBeatAddressProperties,
			errors);
		ValidateUnitObject(
			port,
			"AcqSignal",
			portPath,
			AcqSignalAddressProperties,
			errors);
		ValidateUnitArray(
			port,
			"ScanSignals",
			portPath,
			ScanSignalAddressProperties,
			errors);
		ValidateUnitObject(
			port,
			"LimitVerify",
			portPath,
			LimitVerifyAddressProperties,
			errors);
		ValidateUnitArray(
			port,
			"CompInstalls",
			portPath,
			CompInstallAddressProperties,
			errors);
		ValidateUnitObject(
			port,
			"ObtainProcPar",
			portPath,
			ObtainProcParAddressProperties,
			errors);
	}

	private static void ValidateMesPort(
		JsonElement root,
		ICollection<string> errors)
	{
		var portObject = RequireObject(
			root,
			"MesPort",
			"$",
			errors);
		if (portObject is not { } port)
		{
			return;
		}

		const string portPath = "$.MesPort";
		ValidatePortOptions(port, portPath, errors);
		ValidateUnitArray(
			port,
			"ReadMDatas",
			portPath,
			ReadMDataAddressProperties,
			errors);
		ValidateUnitObject(
			port,
			"CodeReplace",
			portPath,
			CodeReplaceAddressProperties,
			errors);
		ValidateUnitObject(
			port,
			"EquipState",
			portPath,
			EquipStateAddressProperties,
			errors);
	}

	private static void ValidatePortOptions(
		JsonElement port,
		string portPath,
		ICollection<string> errors)
	{
		var portOptionsObject = RequireObject(
			port,
			"PortOptions",
			portPath,
			errors);
		if (portOptionsObject is not { } portOptions)
		{
			return;
		}

		var optionsPath = portPath + ".PortOptions";
		RequireString(portOptions, "Name", optionsPath, errors);
		RequireEnumValue(portOptions, "Kind", optionsPath, errors);
		RequireString(portOptions, "PollInterval", optionsPath, errors);

		var connectionObject = RequireObject(
			portOptions,
			"Connection",
			optionsPath,
			errors);
		if (connectionObject is not { } connection)
		{
			return;
		}

		var connectionPath = optionsPath + ".Connection";
		RequireEnumValue(
			connection,
			"PlcType",
			connectionPath,
			errors);
		RequireString(connection, "RemoteIp", connectionPath, errors);
		RequireNumber(connection, "RemotePort", connectionPath, errors);
		RequireString(connection, "LocalIp", connectionPath, errors);
		RequireNumber(connection, "LocalPort", connectionPath, errors);
		RequireBoolean(connection, "IsBindLocal", connectionPath, errors);
		RequireNumber(connection, "PingNum", connectionPath, errors);
		RequireNumber(connection, "PingTimeout", connectionPath, errors);
	}

	private static void ValidateUnitObject(
		JsonElement parent,
		string propertyName,
		string parentPath,
		IReadOnlyList<string> addressProperties,
		ICollection<string> errors)
	{
		var unitObject = RequireObject(
			parent,
			propertyName,
			parentPath,
			errors);
		if (unitObject is not { } unit)
		{
			return;
		}

		ValidateUnitProperties(
			unit,
			parentPath + "." + propertyName,
			addressProperties,
			errors);
	}

	private static void ValidateUnitArray(
		JsonElement parent,
		string propertyName,
		string parentPath,
		IReadOnlyList<string> addressProperties,
		ICollection<string> errors)
	{
		if (!TryGetProperty(
				parent,
				propertyName,
				out var property))
		{
			errors.Add(
				$"{parentPath}.{propertyName}：缺少必需配置数组。");
			return;
		}

		if (property.ValueKind != JsonValueKind.Array)
		{
			errors.Add(
				$"{parentPath}.{propertyName}：必须是 JSON 数组。");
			return;
		}

		var index = 0;
		foreach (var unit in property.EnumerateArray())
		{
			var unitPath =
				$"{parentPath}.{propertyName}[{index}]";
			if (unit.ValueKind != JsonValueKind.Object)
			{
				errors.Add($"{unitPath}：必须是 JSON 对象。");
				index++;
				continue;
			}

			ValidateUnitProperties(
				unit,
				unitPath,
				addressProperties,
				errors);
			index++;
		}
	}

	private static void ValidateUnitProperties(
		JsonElement unit,
		string unitPath,
		IReadOnlyList<string> addressProperties,
		ICollection<string> errors)
	{
		RequireString(unit, "Key", unitPath, errors);
		RequireString(unit, "Name", unitPath, errors);
		RequireBoolean(unit, "IsEnabled", unitPath, errors);
		foreach (var addressProperty in addressProperties)
		{
			ValidateAddressShape(
				unit,
				addressProperty,
				unitPath,
				errors);
		}
	}

	private static void ValidateAddressShape(
		JsonElement unit,
		string propertyName,
		string unitPath,
		ICollection<string> errors)
	{
		if (!TryGetProperty(unit, propertyName, out var address))
		{
			return;
		}

		var addressPath = unitPath + "." + propertyName;
		if (address.ValueKind == JsonValueKind.Null)
		{
			return;
		}

		if (address.ValueKind != JsonValueKind.Object)
		{
			errors.Add($"{addressPath}：必须是 JSON 对象或 null。");
			return;
		}

		RequireString(address, "AddrLabel", addressPath, errors);
		var splitChar = RequireString(
			address,
			"SplitChar",
			addressPath,
			errors);
		if (splitChar is not null && splitChar.Length != 1)
		{
			errors.Add(
				$"{addressPath}.SplitChar：必须是单个字符。");
		}

		RequireEnumValue(
			address,
			"StorageType",
			addressPath,
			errors);
		RequireEnumValue(
			address,
			"DataType",
			addressPath,
			errors);
		var addressType = RequireInt32(
			address,
			"AddressType",
			addressPath,
			errors);
		var labelIndex = RequireInt32(
			address,
			"LabelIndex",
			addressPath,
			errors);
		var labelLength = RequireInt32(
			address,
			"LabelLength",
			addressPath,
			errors);
		if (addressType is < 0 or > 2)
		{
			errors.Add(
				$"{addressPath}.AddressType：只允许 S0 已确认的 0、1、2。");
		}

		if (labelIndex is < 0)
		{
			errors.Add(
				$"{addressPath}.LabelIndex：不能小于 0。");
		}

		if (labelLength is <= 0)
		{
			errors.Add(
				$"{addressPath}.LabelLength：必须大于 0。");
		}

		if (!TryGetProperty(address, "LabelList", out var labelList))
		{
			errors.Add(
				$"{addressPath}.LabelList：缺少必需字段。");
			return;
		}

		if (labelList.ValueKind != JsonValueKind.Array)
		{
			errors.Add(
				$"{addressPath}.LabelList：必须是 JSON 数组。");
			return;
		}

		var groupIndex = 0;
		foreach (var group in labelList.EnumerateArray())
		{
			var groupPath =
				$"{addressPath}.LabelList[{groupIndex}]";
			if (group.ValueKind != JsonValueKind.Array)
			{
				errors.Add(
					$"{groupPath}：必须是字符串数组。");
				groupIndex++;
				continue;
			}

			var labelIndexInGroup = 0;
			foreach (var label in group.EnumerateArray())
			{
				if (label.ValueKind != JsonValueKind.String)
				{
					errors.Add(
						$"{groupPath}[{labelIndexInGroup}]："
						+ "必须是字符串。");
				}

				labelIndexInGroup++;
			}

			groupIndex++;
		}
	}

	private static JsonElement? RequireObject(
		JsonElement parent,
		string propertyName,
		string parentPath,
		ICollection<string> errors)
	{
		if (!TryGetProperty(parent, propertyName, out var property))
		{
			errors.Add(
				$"{parentPath}.{propertyName}：缺少必需配置对象。");
			return null;
		}

		if (property.ValueKind != JsonValueKind.Object)
		{
			errors.Add(
				$"{parentPath}.{propertyName}：必须是 JSON 对象。");
			return null;
		}

		return property;
	}

	private static string? RequireString(
		JsonElement parent,
		string propertyName,
		string parentPath,
		ICollection<string> errors)
	{
		if (!TryGetProperty(parent, propertyName, out var property))
		{
			errors.Add(
				$"{parentPath}.{propertyName}：缺少必需字段。");
			return null;
		}

		if (property.ValueKind != JsonValueKind.String)
		{
			errors.Add(
				$"{parentPath}.{propertyName}：必须是字符串。");
			return null;
		}

		return property.GetString();
	}

	private static bool RequireBoolean(
		JsonElement parent,
		string propertyName,
		string parentPath,
		ICollection<string> errors)
	{
		if (!TryGetProperty(parent, propertyName, out var property))
		{
			errors.Add(
				$"{parentPath}.{propertyName}：缺少必需字段。");
			return false;
		}

		if (property.ValueKind is not
			(JsonValueKind.True or JsonValueKind.False))
		{
			errors.Add(
				$"{parentPath}.{propertyName}：必须是布尔值。");
			return false;
		}

		return property.GetBoolean();
	}

	private static void RequireNumber(
		JsonElement parent,
		string propertyName,
		string parentPath,
		ICollection<string> errors)
	{
		if (!TryGetProperty(parent, propertyName, out var property))
		{
			errors.Add(
				$"{parentPath}.{propertyName}：缺少必需字段。");
			return;
		}

		if (property.ValueKind != JsonValueKind.Number)
		{
			errors.Add(
				$"{parentPath}.{propertyName}：必须是数字。");
		}
	}

	private static void RequireEnumValue(
		JsonElement parent,
		string propertyName,
		string parentPath,
		ICollection<string> errors)
	{
		if (!TryGetProperty(parent, propertyName, out var property))
		{
			errors.Add(
				$"{parentPath}.{propertyName}：缺少必需字段。");
			return;
		}

		if (property.ValueKind is not
			(JsonValueKind.Number or JsonValueKind.String))
		{
			errors.Add(
				$"{parentPath}.{propertyName}："
				+ "必须是枚举名称或数值。");
		}
	}

	private static int? RequireInt32(
		JsonElement parent,
		string propertyName,
		string parentPath,
		ICollection<string> errors)
	{
		if (!TryGetProperty(parent, propertyName, out var property))
		{
			errors.Add(
				$"{parentPath}.{propertyName}：缺少必需字段。");
			return null;
		}

		if (property.ValueKind != JsonValueKind.Number
			|| !property.TryGetInt32(out var value))
		{
			errors.Add(
				$"{parentPath}.{propertyName}：必须是 32 位整数。");
			return null;
		}

		return value;
	}

	private static bool TryGetProperty(
		JsonElement parent,
		string propertyName,
		out JsonElement value)
	{
		if (parent.ValueKind != JsonValueKind.Object)
		{
			value = default;
			return false;
		}

		foreach (var property in parent.EnumerateObject())
		{
			if (string.Equals(
					property.Name,
					propertyName,
					StringComparison.OrdinalIgnoreCase))
			{
				value = property.Value;
				return true;
			}
		}

		value = default;
		return false;
	}
}

internal static class PlcConfigurationSemanticValidator
{
	internal static void Validate(
		PlcPluginOptions options,
		ICollection<string> errors)
	{
		if (!options.IsEnabled)
		{
			return;
		}

		var context = new ValidationContext(errors);
		ValidatePort(
			options.SignalPort?.PortOptions,
			"$.SignalPort.PortOptions",
			PlcPortKind.Signal,
			context);
		ValidatePort(
			options.MesPort?.PortOptions,
			"$.MesPort.PortOptions",
			PlcPortKind.Mes,
			context);
		ValidatePortNames(options, context);
		ValidateSignalPort(options.SignalPort, context);
		ValidateMesPort(options.MesPort, context);
	}

	private static void ValidatePortNames(
		PlcPluginOptions options,
		ValidationContext context)
	{
		if (options.SignalPort is null || options.MesPort is null)
		{
			return;
		}

		if (string.Equals(
				options.SignalPort.PortOptions.Name,
				options.MesPort.PortOptions.Name,
				StringComparison.Ordinal))
		{
			context.Errors.Add(
				"$.MesPort.PortOptions.Name："
				+ "不能与 SignalPort.PortOptions.Name 相同。");
		}
	}

	private static void ValidatePort(
		PlcPortOptions? portOptions,
		string path,
		PlcPortKind expectedKind,
		ValidationContext context)
	{
		if (portOptions is null)
		{
			context.Errors.Add($"{path}：缺少端口配置。");
			return;
		}

		if (string.IsNullOrWhiteSpace(portOptions.Name))
		{
			context.Errors.Add(
				$"{path}.Name：不能为空。");
		}

		if (portOptions.Kind != expectedKind)
		{
			context.Errors.Add(
				$"{path}.Kind：必须是 {expectedKind}。");
		}

		if (portOptions.PollInterval <= TimeSpan.Zero)
		{
			context.Errors.Add(
				$"{path}.PollInterval：必须大于 0。");
		}

		ValidateConnection(
			portOptions.Connection,
			path + ".Connection",
			context);
	}

	private static void ValidateConnection(
		PlcConnectionSettings? connection,
		string path,
		ValidationContext context)
	{
		if (connection is null)
		{
			context.Errors.Add($"{path}：缺少连接配置。");
			return;
		}

		if (connection.PlcType != PlcProtocol.OmronEip)
		{
			context.Errors.Add(
				$"{path}.PlcType：当前 S0 配置只支持 OmronEip。");
		}

		if (!IPAddress.TryParse(connection.RemoteIp, out _))
		{
			context.Errors.Add(
				$"{path}.RemoteIp：不是有效 IP 地址。");
		}

		if (!IPAddress.TryParse(connection.LocalIp, out _))
		{
			context.Errors.Add(
				$"{path}.LocalIp：不是有效 IP 地址。");
		}

		ValidatePortNumber(
			connection.RemotePort,
			path + ".RemotePort",
			allowZero: false,
			context);
		ValidatePortNumber(
			connection.LocalPort,
			path + ".LocalPort",
			allowZero: true,
			context);
		if (connection.PingNum < 0)
		{
			context.Errors.Add(
				$"{path}.PingNum：不能小于 0。");
		}

		if (connection.PingTimeout <= 0)
		{
			context.Errors.Add(
				$"{path}.PingTimeout：必须大于 0。");
		}
	}

	private static void ValidatePortNumber(
		int value,
		string path,
		bool allowZero,
		ValidationContext context)
	{
		var minimum = allowZero ? 0 : 1;
		if (value < minimum || value > ushort.MaxValue)
		{
			context.Errors.Add(
				$"{path}：必须位于 {minimum} 到 {ushort.MaxValue} 之间。");
		}
	}

	private static void ValidateSignalPort(
		PlcSignalPortOptions? port,
		ValidationContext context)
	{
		if (port is null)
		{
			context.Errors.Add("$.SignalPort：缺少配置。");
			return;
		}

		ValidateCount(
			port.ScanSignals?.Count,
			18,
			"$.SignalPort.ScanSignals",
			context);
		ValidateCount(
			port.CompInstalls?.Count,
			8,
			"$.SignalPort.CompInstalls",
			context);

		ValidateUnitCommon(
			port.HeartBeat,
			"$.SignalPort.HeartBeat",
			context);
		ValidateUnitCommon(
			port.AcqSignal,
			"$.SignalPort.AcqSignal",
			context);
		ValidateUnitCommon(
			port.LimitVerify,
			"$.SignalPort.LimitVerify",
			context);
		ValidateUnitCommon(
			port.ObtainProcPar,
			"$.SignalPort.ObtainProcPar",
			context);

		ValidateHeartBeat(
			port.HeartBeat,
			"$.SignalPort.HeartBeat",
			context);
		ValidateAcqSignal(
			port.AcqSignal,
			"$.SignalPort.AcqSignal",
			context);
		ValidateScanSignals(port.ScanSignals, context);
		ValidateLimitVerify(
			port.LimitVerify,
			"$.SignalPort.LimitVerify",
			context);
		ValidateCompInstalls(port.CompInstalls, context);
		ValidateObtainProcPar(
			port.ObtainProcPar,
			"$.SignalPort.ObtainProcPar",
			context);
	}

	private static void ValidateMesPort(
		PlcMesPortOptions? port,
		ValidationContext context)
	{
		if (port is null)
		{
			context.Errors.Add("$.MesPort：缺少配置。");
			return;
		}

		ValidateCount(
			port.ReadMDatas?.Count,
			6,
			"$.MesPort.ReadMDatas",
			context);
		ValidateUnitCommon(
			port.CodeReplace,
			"$.MesPort.CodeReplace",
			context);
		ValidateUnitCommon(
			port.EquipState,
			"$.MesPort.EquipState",
			context);
		ValidateReadMDatas(port.ReadMDatas, context);
		ValidateCodeReplace(
			port.CodeReplace,
			"$.MesPort.CodeReplace",
			context);
		ValidateEquipState(
			port.EquipState,
			"$.MesPort.EquipState",
			context);
	}

	private static void ValidateHeartBeat(
		ComUnit_HeartBeatOptions unit,
		string path,
		ValidationContext context)
	{
		if (!unit.IsEnabled)
		{
			return;
		}

		if (unit.CycleTime <= 0)
		{
			context.Errors.Add($"{path}.CycleTime：必须大于 0。");
		}

		RequireAddress(
			unit.Address_Send,
			path + ".Address_Send",
			context);
	}

	private static void ValidateAcqSignal(
		ComUnit_AcqSignalOptions unit,
		string path,
		ValidationContext context)
	{
		if (!unit.IsEnabled)
		{
			return;
		}

		RequireAddress(
			unit.Address_Acq,
			path + ".Address_Acq",
			context);
		if (unit.IsSendResult)
		{
			RequireAddress(
				unit.Address_Result,
				path + ".Address_Result",
				context);
		}
		else
		{
			ValidateAddress(
				unit.Address_Result,
				path + ".Address_Result",
				context);
		}

		if (unit.IsSendData)
		{
			RequireAddress(
				unit.Address_Data,
				path + ".Address_Data",
				context);
		}
		else
		{
			ValidateAddress(
				unit.Address_Data,
				path + ".Address_Data",
				context);
		}

		if (unit.DataLength < -1)
		{
			context.Errors.Add(
				$"{path}.DataLength：不能小于 -1。");
		}
	}

	private static void ValidateScanSignals(
		IReadOnlyList<ComUnit_ScanSignalOptions>? units,
		ValidationContext context)
	{
		if (units is null)
		{
			return;
		}

		for (var index = 0; index < units.Count; index++)
		{
			var unit = units[index];
			var path =
				$"$.SignalPort.ScanSignals[{index}]";
			if (unit is null)
			{
				context.Errors.Add($"{path}：配置对象不能为 null。");
				continue;
			}

			ValidateUnitCommon(unit, path, context);
			if (!unit.IsEnabled)
			{
				continue;
			}

			if (unit.FoolProofTime < 0)
			{
				context.Errors.Add(
					$"{path}.FoolProofTime：不能小于 0。");
			}

			if (unit.CodeLength < 0)
			{
				context.Errors.Add(
					$"{path}.CodeLength：不能小于 0。");
			}

			if (!Enum.IsDefined(unit.ScanType))
			{
				context.Errors.Add(
					$"{path}.ScanType：枚举值无效。");
			}

			RequireAddress(
				unit.Address_Acq,
				path + ".Address_Acq",
				context);
			var unloadConfigured = ValidateAddress(
				unit.Address_Unload,
				path + ".Address_Unload",
				context);
			if (unloadConfigured)
			{
				RequireAddress(
					unit.Address_UnloadCode,
					path + ".Address_UnloadCode",
					context);
				RequireAddress(
					unit.Address_UnloadQty,
					path + ".Address_UnloadQty",
					context);
			}
			else
			{
				ValidateAddress(
					unit.Address_UnloadCode,
					path + ".Address_UnloadCode",
					context);
				ValidateAddress(
					unit.Address_UnloadQty,
					path + ".Address_UnloadQty",
					context);
			}

			ValidateConditionalAddress(
				unit.IsSendResult,
				unit.Address_Result,
				path + ".Address_Result",
				context);
			ValidateConditionalAddress(
				unit.IsSendData,
				unit.Address_Data,
				path + ".Address_Data",
				context);
			ValidateConditionalAddress(
				unit.IsSendQty,
				unit.Address_Qty,
				path + ".Address_Qty",
				context);
			ValidateConditionalAddress(
				unit.IsSendUnloadResult,
				unit.Address_UnloadResult,
				path + ".Address_UnloadResult",
				context);
		}
	}

	private static void ValidateLimitVerify(
		ComUnit_LimitVerifyOptions unit,
		string path,
		ValidationContext context)
	{
		if (!unit.IsEnabled)
		{
			return;
		}

		var verifyConfigured = ValidateAddress(
			unit.Address_Verify,
			path + ".Address_Verify",
			context);
		ValidateAddress(
			unit.Address_Logout,
			path + ".Address_Logout",
			context);
		ValidateAddress(
			unit.Address_UserID,
			path + ".Address_UserID",
			context);
		if (verifyConfigured)
		{
			RequireAddress(
				unit.Address_UserID,
				path + ".Address_UserID",
				context);
		}

		ValidateConditionalAddress(
			unit.IsSendResult,
			unit.Address_Result,
			path + ".Address_Result",
			context);
		ValidateConditionalAddress(
			unit.IsSendLimit,
			unit.Address_Limit,
			path + ".Address_Limit",
			context);
		ValidateConditionalAddress(
			unit.IsSendUserName,
			unit.Address_UserName,
			path + ".Address_UserName",
			context);
		if (unit.ID_MaxLength < 0)
		{
			context.Errors.Add(
				$"{path}.ID_MaxLength：不能小于 0。");
		}
	}

	private static void ValidateCompInstalls(
		IReadOnlyList<ComUnit_CompInstallOptions>? units,
		ValidationContext context)
	{
		if (units is null)
		{
			return;
		}

		for (var index = 0; index < units.Count; index++)
		{
			var unit = units[index];
			var path =
				$"$.SignalPort.CompInstalls[{index}]";
			if (unit is null)
			{
				context.Errors.Add($"{path}：配置对象不能为 null。");
				continue;
			}

			ValidateUnitCommon(unit, path, context);
			if (!unit.IsEnabled)
			{
				continue;
			}

			if (unit.FoolProofTime < 0)
			{
				context.Errors.Add(
					$"{path}.FoolProofTime：不能小于 0。");
			}

			if (unit.CodeLength < 0)
			{
				context.Errors.Add(
					$"{path}.CodeLength：不能小于 0。");
			}

			if (!Enum.IsDefined(unit.ScanType))
			{
				context.Errors.Add(
					$"{path}.ScanType：枚举值无效。");
			}

			RequireAddress(
				unit.Address_Acq,
				path + ".Address_Acq",
				context);
			RequireAddress(
				unit.Address_Install,
				path + ".Address_Install",
				context);
			RequireAddress(
				unit.Address_ComponentCode,
				path + ".Address_ComponentCode",
				context);
			RequireAddress(
				unit.Address_Removal,
				path + ".Address_Removal",
				context);
			RequireAddress(
				unit.Address_RemovalCode,
				path + ".Address_RemovalCode",
				context);
			RequireAddress(
				unit.Address_RemovalState,
				path + ".Address_RemovalState",
				context);
			RequireAddress(
				unit.Address_RemovalQty,
				path + ".Address_RemovalQty",
				context);
			ValidateConditionalAddress(
				unit.IsSendInstallResult,
				unit.Address_InstallResult,
				path + ".Address_InstallResult",
				context);
			ValidateConditionalAddress(
				unit.IsSendCode,
				unit.Address_Data,
				path + ".Address_Data",
				context);
			ValidateConditionalAddress(
				unit.IsSendQty,
				unit.Address_MaxQty,
				path + ".Address_MaxQty",
				context);
			ValidateConditionalAddress(
				unit.IsSendQty,
				unit.Address_AlertQty,
				path + ".Address_AlertQty",
				context);
			ValidateConditionalAddress(
				unit.IsSendQty,
				unit.Address_UsedQty,
				path + ".Address_UsedQty",
				context);
			ValidateConditionalAddress(
				unit.IsSendRemovalResult,
				unit.Address_RemovalResult,
				path + ".Address_RemovalResult",
				context);
			if (unit.IsToolingUsageEnabled
				&& unit.UploadToolUsageTimeSpan <= 0)
			{
				context.Errors.Add(
					$"{path}.UploadToolUsageTimeSpan："
					+ "启用工装使用跟踪时必须大于 0。");
			}
		}
	}

	private static void ValidateObtainProcPar(
		ComUnit_ObtainProcParOptions unit,
		string path,
		ValidationContext context)
	{
		if (!unit.IsEnabled)
		{
			return;
		}

		RequireAddress(
			unit.Address_ObtainPar,
			path + ".Address_ObtainPar",
			context);
	}

	private static void ValidateReadMDatas(
		IReadOnlyList<ComUnit_ReadMDataOptions>? units,
		ValidationContext context)
	{
		if (units is null)
		{
			return;
		}

		for (var index = 0; index < units.Count; index++)
		{
			var unit = units[index];
			var path = $"$.MesPort.ReadMDatas[{index}]";
			if (unit is null)
			{
				context.Errors.Add($"{path}：配置对象不能为 null。");
				continue;
			}

			ValidateUnitCommon(unit, path, context);
			if (!unit.IsEnabled)
			{
				continue;
			}

			if (!Enum.IsDefined(unit.DataType))
			{
				context.Errors.Add(
					$"{path}.DataType：枚举值无效。");
			}

			RequireAddress(
				unit.Addr_TriggerReadData,
				path + ".Addr_TriggerReadData",
				context);
			RequireAddress(
				unit.Addr_ReadIntData,
				path + ".Addr_ReadIntData",
				context);
			RequireAddress(
				unit.Addr_ReadStrData,
				path + ".Addr_ReadStrData",
				context);
		}
	}

	private static void ValidateCodeReplace(
		ComUnit_CodeReplaceOptions unit,
		string path,
		ValidationContext context)
	{
		if (!unit.IsEnabled)
		{
			return;
		}

		RequireAddress(
			unit.Addr_TriggerReadData,
			path + ".Addr_TriggerReadData",
			context);
		RequireAddress(
			unit.Addr_ReadCodeData,
			path + ".Addr_ReadCodeData",
			context);
		RequireAddress(
			unit.Addr_ReadNumData,
			path + ".Addr_ReadNumData",
			context);
		RequireAddress(
			unit.Addr_CodeScanTime,
			path + ".Addr_CodeScanTime",
			context);
		RequireAddress(
			unit.Addr_MaterialCode,
			path + ".Addr_MaterialCode",
			context);
		RequireAddress(
			unit.Addr_MaterialUseQty,
			path + ".Addr_MaterialUseQty",
			context);
		RequireAddress(
			unit.Addr_MaterialUseUp,
			path + ".Addr_MaterialUseUp",
			context);
		RequireAddress(
			unit.Addr_BatteryNGType,
			path + ".Addr_BatteryNGType",
			context);
		RequireAddress(
			unit.Addr_ReadFinish,
			path + ".Addr_ReadFinish",
			context);
	}

	private static void ValidateEquipState(
		ComUnit_EquipStateOptions unit,
		string path,
		ValidationContext context)
	{
		if (!unit.IsEnabled)
		{
			return;
		}

		RequireAddress(
			unit.Addr_EquipState,
			path + ".Addr_EquipState",
			context);
	}

	private static void ValidateUnitCommon<T>(
		T? unit,
		string path,
		ValidationContext context)
		where T : class
	{
		if (unit is null)
		{
			context.Errors.Add($"{path}：缺少配置对象。");
			return;
		}

		var (key, name) = unit switch
		{
			ComUnit_HeartBeatOptions options =>
				(options.Key, options.Name),
			ComUnit_AcqSignalOptions options =>
				(options.Key, options.Name),
			ComUnit_ScanSignalOptions options =>
				(options.Key, options.Name),
			ComUnit_LimitVerifyOptions options =>
				(options.Key, options.Name),
			ComUnit_CompInstallOptions options =>
				(options.Key, options.Name),
			ComUnit_ObtainProcParOptions options =>
				(options.Key, options.Name),
			ComUnit_ReadMDataOptions options =>
				(options.Key, options.Name),
			ComUnit_CodeReplaceOptions options =>
				(options.Key, options.Name),
			ComUnit_EquipStateOptions options =>
				(options.Key, options.Name),
			_ => throw new ArgumentOutOfRangeException(
				nameof(unit),
				unit.GetType().Name,
				"未知通讯单元配置类型。")
		};

		if (string.IsNullOrWhiteSpace(name))
		{
			context.Errors.Add(
				$"{path}.Name：不能为空。");
		}

		if (string.IsNullOrWhiteSpace(key))
		{
			context.Errors.Add(
				$"{path}.Key：不能为空。");
			return;
		}

		if (!context.UnitKeys.TryAdd(key, path))
		{
			var previousPath = context.UnitKeys[key];
			context.Errors.Add(
				$"{path}.Key：'{key}' 与 {previousPath}.Key 重复。");
		}
	}

	private static void ValidateCount(
		int? actual,
		int expected,
		string path,
		ValidationContext context)
	{
		if (actual is null)
		{
			context.Errors.Add($"{path}：缺少实例集合。");
			return;
		}

		if (actual.Value != expected)
		{
			context.Errors.Add(
				$"{path}：S0 要求 {expected} 个实例，"
				+ $"当前为 {actual.Value}。");
		}
	}

	private static void ValidateConditionalAddress(
		bool required,
		AddrInfo? address,
		string path,
		ValidationContext context)
	{
		if (required)
		{
			RequireAddress(address, path, context);
		}
		else
		{
			ValidateAddress(address, path, context);
		}
	}

	private static void RequireAddress(
		AddrInfo? address,
		string path,
		ValidationContext context)
	{
		if (!ValidateAddress(address, path, context))
		{
			context.Errors.Add(
				$"{path}：必需地址缺失或为空。");
		}
	}

	private static bool ValidateAddress(
		AddrInfo? address,
		string path,
		ValidationContext context)
	{
		if (address is null)
		{
			return false;
		}

		if (address is not AddrInfo_OMRON_EIP omronAddress)
		{
			context.Errors.Add(
				$"{path}：必须是 PLC.AddrInfo_OMRON_EIP。");
			return false;
		}

		if (omronAddress.SplitChar == '\0')
		{
			context.Errors.Add(
				$"{path}.SplitChar：不能为空字符。");
		}

		if (!Enum.IsDefined(omronAddress.StorageType))
		{
			context.Errors.Add(
				$"{path}.StorageType：枚举值无效。");
		}

		if (!Enum.IsDefined(omronAddress.DataType))
		{
			context.Errors.Add(
				$"{path}.DataType：枚举值无效。");
		}

		if (omronAddress.StorageType
				== Param_OMRON_EIP.EStorageType.CHAR
			&& omronAddress.DataType
				is not (
					Param_OMRON_EIP.EDataType.STRING
					or Param_OMRON_EIP.EDataType.STRING2))
		{
			context.Errors.Add(
				$"{path}：StorageType=CHAR 时 DataType 必须为 STRING。");
		}

		if (omronAddress.StorageType
				== Param_OMRON_EIP.EStorageType.VALUE
			&& omronAddress.DataType
				is Param_OMRON_EIP.EDataType.STRING
					or Param_OMRON_EIP.EDataType.STRING2)
		{
			context.Errors.Add(
				$"{path}：StorageType=VALUE 时不能使用 STRING。");
		}

		if (omronAddress.AddressType is < 0 or > 2)
		{
			context.Errors.Add(
				$"{path}.AddressType：只允许 S0 已确认的 0、1、2。");
		}

		if (omronAddress.LabelIndex < 0)
		{
			context.Errors.Add(
				$"{path}.LabelIndex：不能小于 0。");
		}

		if (omronAddress.LabelLength <= 0)
		{
			context.Errors.Add(
				$"{path}.LabelLength：必须大于 0。");
		}

		var groups = omronAddress.LabelList;
		var addressLabelEmpty =
			string.IsNullOrWhiteSpace(omronAddress.AddrLabel);
		var totalLabelCount = 0;
		var labels = new List<string>();
		if (groups is not null)
		{
			for (var groupIndex = 0;
				 groupIndex < groups.Count;
				 groupIndex++)
			{
				var group = groups[groupIndex];
				var groupPath = $"{path}.LabelList[{groupIndex}]";
				if (group is null)
				{
					context.Errors.Add(
						$"{groupPath}：标签组不能为 null。");
					continue;
				}

				if (group.Length == 0)
				{
					context.Errors.Add(
						$"{groupPath}：标签组不能为空。");
				}

				for (var labelIndex = 0;
					 labelIndex < group.Length;
					 labelIndex++)
				{
					var label = group[labelIndex];
					if (string.IsNullOrWhiteSpace(label))
					{
						context.Errors.Add(
							$"{groupPath}[{labelIndex}]：标签不能为空。");
						continue;
					}

					totalLabelCount++;
					labels.Add(label);
				}
			}
		}

		if (addressLabelEmpty && totalLabelCount == 0)
		{
			return false;
		}

		if (addressLabelEmpty || totalLabelCount == 0)
		{
			context.Errors.Add(
				$"{path}：AddrLabel 与 LabelList 必须同时配置。");
		}

		if (omronAddress.AddressType == 1
			&& (groups is null
				|| groups.Count != 1
				|| totalLabelCount != 1))
		{
			context.Errors.Add(
				$"{path}：AddressType=1 时必须只有一个标签。");
		}

		if (omronAddress.AddressType == 2
			&& totalLabelCount != omronAddress.LabelLength)
		{
			context.Errors.Add(
				$"{path}.LabelLength：与 LabelList 标签总数不一致。");
		}

		var localLabels = new HashSet<string>(StringComparer.Ordinal);
		foreach (var label in labels)
		{
			if (!localLabels.Add(label))
			{
				context.Errors.Add(
					$"{path}：内部重复配置标签 '{label}'。");
				continue;
			}

			if (!context.AddressLabels.TryAdd(label, path))
			{
				var previousPath = context.AddressLabels[label];
				context.Errors.Add(
					$"{path}：标签 '{label}' 与 "
					+ $"{previousPath} 冲突。");
			}
		}

		return true;
	}

	private sealed class ValidationContext
	{
		internal ValidationContext(ICollection<string> errors)
		{
			Errors = errors;
		}

		internal ICollection<string> Errors { get; }

		internal Dictionary<string, string> UnitKeys { get; } =
			new(StringComparer.Ordinal);

		internal Dictionary<string, string> AddressLabels { get; } =
			new(StringComparer.Ordinal);
	}
}

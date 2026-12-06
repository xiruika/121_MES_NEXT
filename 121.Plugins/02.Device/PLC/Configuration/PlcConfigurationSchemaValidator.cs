using System.Text.Json;

namespace Mes121.DevicePlugin.Plc;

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

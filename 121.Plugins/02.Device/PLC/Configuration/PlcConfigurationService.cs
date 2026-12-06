using System.Text.Json;
using Mes121.Contracts;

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

using System;
using System.Collections.Generic;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 表示一次未抛异常但返回失败的端口通讯操作。
/// </summary>
public sealed record PlcPortOperationFailure
{
	public PlcPortOperationFailure(
		string portName,
		string unitKey,
		ComUnitOperation operation,
		DateTimeOffset occurredAt,
		string reason,
		Exception? exception,
		string? writeResult,
		string[]? data)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(
			portName,
			nameof(portName));
		ArgumentException.ThrowIfNullOrWhiteSpace(
			unitKey,
			nameof(unitKey));
		if (!Enum.IsDefined(operation))
		{
			throw new ArgumentOutOfRangeException(
				nameof(operation),
				operation,
				"通讯单元操作类型无效。");
		}
		ArgumentException.ThrowIfNullOrWhiteSpace(
			reason,
			nameof(reason));

		PortName = portName;
		UnitKey = unitKey;
		Operation = operation;
		OccurredAt = occurredAt;
		Reason = reason;
		Exception = exception;
		WriteResult = writeResult;
		Data = data is null
			? null
			: Array.AsReadOnly((string[])data.Clone());
	}

	public string PortName { get; }

	public string UnitKey { get; }

	public ComUnitOperation Operation { get; }

	public DateTimeOffset OccurredAt { get; }

	public string Reason { get; }

	public Exception? Exception { get; }

	public string? WriteResult { get; }

	public IReadOnlyList<string>? Data { get; }
}

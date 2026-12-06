using System;
using System.Collections.Generic;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 表示一个已出队写请求的最终结果。
/// </summary>
public sealed record PlcPortWriteResult
{
	public PlcPortWriteResult(
		string portName,
		string unitKey,
		bool succeeded,
		string writeResult,
		string[]? data,
		DateTimeOffset occurredAt,
		string? failureReason,
		Exception? exception)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(
			portName,
			nameof(portName));
		ArgumentException.ThrowIfNullOrWhiteSpace(
			unitKey,
			nameof(unitKey));
		ArgumentNullException.ThrowIfNull(
			writeResult,
			nameof(writeResult));

		PortName = portName;
		UnitKey = unitKey;
		Succeeded = succeeded;
		WriteResult = writeResult;
		Data = data is null
			? null
			: Array.AsReadOnly((string[])data.Clone());
		OccurredAt = occurredAt;
		FailureReason = failureReason;
		Exception = exception;
	}

	public string PortName { get; }

	public string UnitKey { get; }

	public bool Succeeded { get; }

	public string WriteResult { get; }

	public IReadOnlyList<string>? Data { get; }

	public DateTimeOffset OccurredAt { get; }

	public string? FailureReason { get; }

	public Exception? Exception { get; }
}

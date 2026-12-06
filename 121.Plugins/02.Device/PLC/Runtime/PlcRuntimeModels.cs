using System;
using System.Collections.Generic;

namespace Mes121.DevicePlugin.Plc;

public enum PlcConnectionState
{
	Disconnected,
	Connecting,
	Connected,
	Reconnecting,
	Faulted,
	Disposed
}

public enum PlcProtocol
{
	MelsecMc,
	OmronFins,
	OmronEip,
	BeckhoffAds,
	ModbusTcp,
	ModbusRtu,
	ModbusAscii
}

public enum PlcPortKind
{
	Signal,
	Mes
}

public sealed class PlcConnectionStateChangedEventArgs(string portName, PlcConnectionState oldState, PlcConnectionState newState, int reconnectAttempt, DateTimeOffset timestamp, Exception? exception) : EventArgs
{
	public string PortName { get; } = portName ?? throw new ArgumentNullException("portName");

	public PlcConnectionState OldState { get; } = oldState;

	public PlcConnectionState NewState { get; } = newState;

	public int ReconnectAttempt { get; } = reconnectAttempt;

	public DateTimeOffset Timestamp { get; } = timestamp;

	public Exception? Exception { get; } = exception;
}

public sealed class PlcClientMessageEventArgs(int type, int level, string? description, string? source, DateTimeOffset timestamp) : EventArgs
{
	public int Type { get; } = type;

	public int Level { get; } = level;

	public string? Description { get; } = description;

	public string? Source { get; } = source;

	public DateTimeOffset Timestamp { get; } = timestamp;
}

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

public sealed record PlcReadResult
{
	public PlcReadResult(bool succeeded, object[]? values = null)
	{
		Succeeded = succeeded;
		Values = values ?? Array.Empty<object>();
	}

	public bool Succeeded { get; }

	public object[] Values { get; }
}

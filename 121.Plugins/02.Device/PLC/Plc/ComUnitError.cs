using System;

namespace Mes121.DevicePlugin.Plc;

public sealed record ComUnitError
{
	public string UnitKey { get; }

	public ComUnitOperation Operation { get; }

	public Exception Exception { get; }

	public DateTimeOffset OccurredAt { get; }

	public ComUnitError(
		string unitKey,
		ComUnitOperation operation,
		Exception exception,
		DateTimeOffset occurredAt)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(
			unitKey,
			nameof(unitKey));
		ArgumentNullException.ThrowIfNull(exception, "exception");
		if (!Enum.IsDefined(operation))
		{
			throw new ArgumentOutOfRangeException("operation", operation, "通讯单元操作类型无效。");
		}
		UnitKey = unitKey;
		Operation = operation;
		Exception = exception;
		OccurredAt = occurredAt;
	}
}

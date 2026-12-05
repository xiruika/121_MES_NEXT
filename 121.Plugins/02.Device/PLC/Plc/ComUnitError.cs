using System;

namespace Mes121.DevicePlugin.Plc;

public sealed record ComUnitError
{
	public ComUnitOperation Operation { get; }

	public Exception Exception { get; }

	public DateTimeOffset OccurredAt { get; }

	public ComUnitError(ComUnitOperation operation, Exception exception, DateTimeOffset occurredAt)
	{
		ArgumentNullException.ThrowIfNull(exception, "exception");
		if (!Enum.IsDefined(operation))
		{
			throw new ArgumentOutOfRangeException("operation", operation, "通讯单元操作类型无效。");
		}
		Operation = operation;
		Exception = exception;
		OccurredAt = occurredAt;
	}
}

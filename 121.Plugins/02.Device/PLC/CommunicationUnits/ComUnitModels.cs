using System;

namespace Mes121.DevicePlugin.Plc;

public enum ComUnitAddressAccess
{
	Read,
	Write,
	ReadWrite
}

public enum ComUnitOperation
{
	Execute,
	Write,
	Stop
}

public enum ComUnitRuntimeState
{
	Idle,
	Running,
	Faulted,
	Stopped
}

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

public sealed record ComUnitAddressConfiguration
{
	public string Name { get; }

	public string? Address { get; }

	public ComUnitAddressAccess Access { get; }

	public bool IsConfigured => !string.IsNullOrWhiteSpace(Address);

	public ComUnitAddressConfiguration(string name, string? address, ComUnitAddressAccess access = ComUnitAddressAccess.ReadWrite)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name, "name");
		if (!Enum.IsDefined(access))
		{
			throw new ArgumentOutOfRangeException("access", access, "通讯单元地址访问方向无效。");
		}
		Name = name;
		Address = address;
		Access = access;
	}
}

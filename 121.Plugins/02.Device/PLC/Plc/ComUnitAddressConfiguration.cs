using System;

namespace Mes121.DevicePlugin.Plc;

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

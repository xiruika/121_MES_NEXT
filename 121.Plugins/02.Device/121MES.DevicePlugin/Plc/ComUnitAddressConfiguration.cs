namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 描述通讯单元的一个具名设备地址。
/// </summary>
public sealed record ComUnitAddressConfiguration
{
    /// <summary>
    /// 初始化地址配置。
    /// </summary>
    /// <param name="name">通讯单元内部使用的地址键。</param>
    /// <param name="address">设备地址；允许为空，以表达现场未配置的地址槽。</param>
    /// <param name="access">访问方向。</param>
    public ComUnitAddressConfiguration(
        string name,
        string? address,
        ComUnitAddressAccess access = ComUnitAddressAccess.ReadWrite)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!Enum.IsDefined(access))
        {
            throw new ArgumentOutOfRangeException(
                nameof(access),
                access,
                "通讯单元地址访问方向无效。");
        }

        Name = name;
        Address = address;
        Access = access;
    }

    /// <summary>
    /// 获取通讯单元内部使用的地址键。
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// 获取设备地址；未配置时为空。
    /// </summary>
    public string? Address { get; }

    /// <summary>
    /// 获取访问方向。
    /// </summary>
    public ComUnitAddressAccess Access { get; }

    /// <summary>
    /// 获取地址是否已配置。
    /// </summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Address);
}

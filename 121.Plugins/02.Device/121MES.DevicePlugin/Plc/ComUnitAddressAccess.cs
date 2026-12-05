namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 定义通讯单元地址的访问方向。
/// </summary>
public enum ComUnitAddressAccess
{
    /// <summary>
    /// 仅从设备读取。
    /// </summary>
    Read,

    /// <summary>
    /// 仅向设备写入。
    /// </summary>
    Write,

    /// <summary>
    /// 可读可写。
    /// </summary>
    ReadWrite
}

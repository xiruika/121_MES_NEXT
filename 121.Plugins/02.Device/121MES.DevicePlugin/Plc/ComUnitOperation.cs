namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 定义可能产生通讯单元错误状态的操作。
/// </summary>
public enum ComUnitOperation
{
    /// <summary>
    /// 执行读取或信号处理。
    /// </summary>
    Execute,

    /// <summary>
    /// 写回处理结果。
    /// </summary>
    Write,

    /// <summary>
    /// 停止通讯单元。
    /// </summary>
    Stop
}

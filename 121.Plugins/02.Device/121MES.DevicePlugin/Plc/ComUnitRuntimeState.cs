namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 定义通讯单元的当前运行状态。
/// </summary>
public enum ComUnitRuntimeState
{
    /// <summary>
    /// 空闲或最近一次操作成功。
    /// </summary>
    Idle,

    /// <summary>
    /// 正在执行读写操作。
    /// </summary>
    Running,

    /// <summary>
    /// 最近一次操作失败。
    /// </summary>
    Faulted,

    /// <summary>
    /// 已停止。
    /// </summary>
    Stopped
}

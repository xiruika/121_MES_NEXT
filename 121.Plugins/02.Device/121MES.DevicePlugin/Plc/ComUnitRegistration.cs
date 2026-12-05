namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 表示通讯单元在一次明确注册中的执行位置。
/// </summary>
/// <param name="ExecutionIndex">
/// 由注册顺序产生的执行位置；不来自任何类型编号。
/// </param>
/// <param name="Unit">已注册的通讯单元。</param>
public sealed record ComUnitRegistration(
    int ExecutionIndex,
    IPlcCommunicationUnit Unit);

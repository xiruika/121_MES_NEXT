namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 旧项目中的 PLC 端口用途。
/// </summary>
public enum PlcPortKind
{
    /// <summary>信号读取及流程交互端口。</summary>
    Signal,

    /// <summary>MES 流程交互端口。</summary>
    Mes
}

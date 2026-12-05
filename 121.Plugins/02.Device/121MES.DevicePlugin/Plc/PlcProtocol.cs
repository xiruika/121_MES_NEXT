namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 与旧 PLC.dll 中 EPLCType 数值保持一致的协议类型。
/// </summary>
public enum PlcProtocol
{
    /// <summary>三菱 MC 协议。</summary>
    MelsecMc = 0,

    /// <summary>欧姆龙 FINS 协议。</summary>
    OmronFins = 1,

    /// <summary>欧姆龙 EtherNet/IP 协议。</summary>
    OmronEip = 2,

    /// <summary>Beckhoff TwinCAT ADS 协议。</summary>
    BeckhoffAds = 3,

    /// <summary>Modbus TCP 协议。</summary>
    ModbusTcp = 4,

    /// <summary>Modbus RTU 协议。</summary>
    ModbusRtu = 5,

    /// <summary>Modbus ASCII 协议。</summary>
    ModbusAscii = 6
}

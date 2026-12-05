namespace Mes121.DevicePlugin.Socket;

/// <summary>
/// 管理旧 Socket 线格式所需的 BinaryFormatter 兼容开关。
/// </summary>
public static class LegacyBinaryFormatterCompatibility
{
    /// <summary>
    /// .NET 运行时使用的兼容开关名称。
    /// </summary>
    public const string SwitchName =
        "System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization";

    /// <summary>
    /// 获取当前进程是否已启用兼容开关。
    /// </summary>
    public static bool IsEnabled =>
        AppContext.TryGetSwitch(SwitchName, out var enabled) && enabled;

    /// <summary>
    /// 显式启用旧 BinaryFormatter 线格式。
    /// </summary>
    public static void Enable()
    {
        AppContext.SetSwitch(SwitchName, isEnabled: true);
    }
}

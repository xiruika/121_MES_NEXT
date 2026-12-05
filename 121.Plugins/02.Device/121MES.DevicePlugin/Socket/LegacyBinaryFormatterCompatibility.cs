namespace Mes121.DevicePlugin.Socket;

/// <summary>
/// 管理旧 Socket 线格式所需的 BinaryFormatter 兼容开关。
/// </summary>
/// <remarks>
/// 运行时开关是进程级设置。租约只由 LegacySocketServerService
/// 在旧服务运行期间持有，最后一个服务停止后恢复进入前的状态。
/// </remarks>
public static class LegacyBinaryFormatterCompatibility
{
    private static readonly object SyncRoot = new();
    private static int _activeLeaseCount;
    private static bool _enabledByLease;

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
    /// 为旧 Socket 服务获取兼容开关租约。
    /// </summary>
    /// <returns>本次获取是否首次将该进程开关从关闭改为启用。</returns>
    internal static bool Acquire()
    {
        lock (SyncRoot)
        {
            var alreadyEnabled = IsEnabled;

            if (_activeLeaseCount == 0)
            {
                _enabledByLease = !alreadyEnabled;
            }

            if (!alreadyEnabled)
            {
                SetSwitch(isEnabled: true);
            }

            _activeLeaseCount++;
            return !alreadyEnabled;
        }
    }

    /// <summary>
    /// 释放旧 Socket 服务兼容开关租约。
    /// </summary>
    /// <returns>最后一个租约释放时是否关闭了由本类启用的进程开关。</returns>
    internal static bool Release()
    {
        lock (SyncRoot)
        {
            if (_activeLeaseCount == 0)
            {
                return false;
            }

            _activeLeaseCount--;
            if (_activeLeaseCount > 0)
            {
                return false;
            }

            var shouldDisable = _enabledByLease;
            _enabledByLease = false;

            if (!shouldDisable)
            {
                return false;
            }

            SetSwitch(isEnabled: false);
            return true;
        }
    }

    private static void SetSwitch(bool isEnabled)
    {
        AppContext.SetSwitch(SwitchName, isEnabled);
    }
}

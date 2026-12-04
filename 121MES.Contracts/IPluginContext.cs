namespace Mes121.Contracts;

/// <summary>
/// 提供给插件使用的基础宿主能力。
/// </summary>
public interface IPluginContext
{
    /// <summary>
    /// 记录普通日志。
    /// </summary>
    void LogInfo(string message);

    /// <summary>
    /// 记录错误日志，可附带异常。
    /// </summary>
    void LogError(string message, Exception? exception = null);

    /// <summary>
    /// 读取配置；不存在时返回 null。
    /// </summary>
    string? GetConfig(string key);

    /// <summary>
    /// 保存配置。
    /// </summary>
    void SaveConfig(string key, string value);
}

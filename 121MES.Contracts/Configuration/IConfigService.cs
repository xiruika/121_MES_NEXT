namespace Mes121.Contracts.Configuration;

/// <summary>
/// 基础字符串配置服务。
/// </summary>
public interface IConfigService
{
    /// <summary>
    /// 读取字符串配置；配置不存在或读取失败时返回默认值。
    /// </summary>
    string GetString(string key, string defaultValue);

    /// <summary>
    /// 保存字符串配置；保存失败时记录日志并返回 false。
    /// </summary>
    bool SaveString(string key, string value);
}

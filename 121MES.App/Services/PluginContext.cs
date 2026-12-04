using Mes121.Contracts;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;

namespace Mes121.App.Services;

/// <summary>
/// 使用应用内部日志和配置服务实现插件上下文。
/// </summary>
internal sealed class PluginContext : IPluginContext
{
    private readonly ILogService _logService;
    private readonly IConfigService _configService;

    public PluginContext(ILogService logService, IConfigService configService)
    {
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
        _configService = configService ?? throw new ArgumentNullException(nameof(configService));
    }

    /// <summary>
    /// 记录普通日志。
    /// </summary>
    public void LogInfo(string message)
    {
        _logService.Info(message);
    }

    /// <summary>
    /// 记录错误日志，可附带异常。
    /// </summary>
    public void LogError(string message, Exception? exception = null)
    {
        if (exception is null)
        {
            _logService.Error(message);
            return;
        }

        _logService.Error(message, exception);
    }

    /// <summary>
    /// 读取配置；不存在时返回 null。
    /// </summary>
    public string? GetConfig(string key)
    {
        return _configService.GetString(key, defaultValue: null!);
    }

    /// <summary>
    /// 保存配置。
    /// </summary>
    public void SaveConfig(string key, string value)
    {
        _configService.SaveString(key, value);
    }
}

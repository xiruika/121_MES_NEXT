using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 使用旧 PLC.dll 创建兼容客户端。
/// </summary>
public sealed class LegacyPlcClientFactory : IPlcClientFactory
{
    private readonly ILogService _logService;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 初始化旧 PLC 客户端工厂。
    /// </summary>
    /// <param name="logService">统一日志服务。</param>
    /// <param name="timeProvider">时间提供器，测试时可替换。</param>
    public LegacyPlcClientFactory(
        ILogService logService,
        TimeProvider? timeProvider = null)
    {
        _logService = logService
            ?? throw new ArgumentNullException(nameof(logService));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public IPlcClient Create(
        string portName,
        PlcConnectionSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(portName);
        ArgumentNullException.ThrowIfNull(settings);

        return new LegacyPlcClient(
            portName,
            settings,
            _logService,
            _timeProvider);
    }
}

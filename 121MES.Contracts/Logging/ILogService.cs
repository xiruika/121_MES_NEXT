namespace Mes121.Contracts.Logging;

/// <summary>
/// 定义应用统一使用的日志操作。
/// </summary>
public interface ILogService
{
    /// <summary>
    /// 记录普通信息日志。
    /// </summary>
    /// <param name="message">日志内容。</param>
    void Info(string message);

    /// <summary>
    /// 记录错误日志。
    /// </summary>
    /// <param name="message">错误内容。</param>
    void Error(string message);

    /// <summary>
    /// 记录异常对象。
    /// </summary>
    /// <param name="exception">需要记录的异常。</param>
    void Error(Exception exception);

    /// <summary>
    /// 同时记录错误消息和异常对象。
    /// </summary>
    /// <param name="message">错误内容。</param>
    /// <param name="exception">需要记录的异常。</param>
    void Error(string message, Exception exception);
}

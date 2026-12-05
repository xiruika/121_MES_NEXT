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
    /// 记录带来源的普通信息日志。
    /// </summary>
    /// <param name="message">日志内容。</param>
    /// <param name="source">日志来源。</param>
    void Info(string message, string source) => Info(message);

    /// <summary>
    /// 记录报警日志。
    /// </summary>
    /// <param name="message">报警内容。</param>
    void Alarm(string message) => Info($"[报警] {message}");

    /// <summary>
    /// 记录带来源的报警日志。
    /// </summary>
    /// <param name="message">报警内容。</param>
    /// <param name="source">日志来源。</param>
    void Alarm(string message, string source) => Alarm(message);

    /// <summary>
    /// 记录错误日志。
    /// </summary>
    /// <param name="message">错误内容。</param>
    void Error(string message);

    /// <summary>
    /// 记录带来源的错误日志。
    /// </summary>
    /// <param name="message">错误内容。</param>
    /// <param name="source">日志来源。</param>
    void Error(string message, string source) => Error(message);

    /// <summary>
    /// 记录异常对象。
    /// </summary>
    /// <param name="exception">需要记录的异常。</param>
    void Error(Exception exception);

    /// <summary>
    /// 记录带来源的异常对象。
    /// </summary>
    /// <param name="exception">需要记录的异常。</param>
    /// <param name="source">日志来源。</param>
    void Error(Exception exception, string source) => Error(exception);

    /// <summary>
    /// 同时记录错误消息和异常对象。
    /// </summary>
    /// <param name="message">错误内容。</param>
    /// <param name="exception">需要记录的异常。</param>
    void Error(string message, Exception exception);

    /// <summary>
    /// 同时记录带来源的错误消息和异常对象。
    /// </summary>
    /// <param name="message">错误内容。</param>
    /// <param name="exception">需要记录的异常。</param>
    /// <param name="source">日志来源。</param>
    void Error(string message, Exception exception, string source)
        => Error(message, exception);
}

using System.Globalization;
using System.IO;
using System.Text;
using Mes121.Contracts.Logging;

namespace Mes121.App.Services;

/// <summary>
/// 提供线程安全的公共文件日志服务。
/// </summary>
/// <remarks>
/// 默认写入程序目录下的 Logs/yyyy-MM-dd.log，首次写入时自动创建目录。
/// 支持多个后台任务并发写入，日志写入失败时不会向调用方抛出异常。
/// </remarks>
public sealed class FileLogService : ILogService, IDisposable
{
    private const string DefaultLogDirectoryName = "Logs";
    private const string InfoLevel = "INFO";
    private const string ErrorLevel = "ERROR";

    private readonly object _syncRoot = new();
    private readonly string _logDirectory;

    private StreamWriter? _writer;
    private DateOnly? _writerDate;
    private bool _disposed;

    /// <summary>
    /// 创建文件日志服务；未指定目录时使用程序目录下的 Logs。
    /// </summary>
    /// <param name="logDirectory">可选的日志目录。</param>
    public FileLogService(string? logDirectory = null)
    {
        var requestedDirectory = string.IsNullOrWhiteSpace(logDirectory)
            ? Path.Combine(AppContext.BaseDirectory, DefaultLogDirectoryName)
            : logDirectory;

        try
        {
            _logDirectory = Path.GetFullPath(requestedDirectory);
        }
        catch (Exception)
        {
            _logDirectory = string.Empty;
        }
    }

    /// <summary>
    /// 获取实际使用的日志目录；路径无效时为空字符串。
    /// </summary>
    public string LogDirectory => _logDirectory;

    /// <summary>
    /// 记录普通信息日志。
    /// </summary>
    /// <param name="message">日志内容。</param>
    public void Info(string message)
    {
        Write(InfoLevel, message, null);
    }

    /// <summary>
    /// 记录错误日志。
    /// </summary>
    /// <param name="message">错误内容。</param>
    public void Error(string message)
    {
        Write(ErrorLevel, message, null);
    }

    /// <summary>
    /// 记录异常对象及其完整信息。
    /// </summary>
    /// <param name="exception">需要记录的异常。</param>
    public void Error(Exception exception)
    {
        Write(ErrorLevel, exception?.Message ?? string.Empty, exception);
    }

    /// <summary>
    /// 同时记录错误消息和异常对象。
    /// </summary>
    /// <param name="message">错误内容。</param>
    /// <param name="exception">需要记录的异常。</param>
    public void Error(string message, Exception exception)
    {
        Write(ErrorLevel, message, exception);
    }

    /// <summary>
    /// 关闭并释放当前日志文件；重复调用安全。
    /// </summary>
    public void Dispose()
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CloseWriter();
        }
    }

    private void Write(string level, string? message, Exception? exception)
    {
        lock (_syncRoot)
        {
            if (_disposed || _logDirectory.Length == 0)
            {
                return;
            }

            try
            {
                var now = DateTimeOffset.Now;
                var writer = GetWriter(DateOnly.FromDateTime(now.DateTime));
                writer.Write(FormatEntry(now, level, message, exception));
            }
            catch (Exception)
            {
                CloseWriter();
            }
        }
    }

    private StreamWriter GetWriter(DateOnly date)
    {
        if (_writer is not null && _writerDate == date)
        {
            return _writer;
        }

        CloseWriter();
        Directory.CreateDirectory(_logDirectory);

        var fileName = $"{date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.log";
        var filePath = Path.Combine(_logDirectory, fileName);
        _writer = OpenWriter(filePath);
        _writerDate = date;

        return _writer;
    }

    private static StreamWriter OpenWriter(string filePath)
    {
        var stream = new FileStream(
            filePath,
            FileMode.Append,
            FileAccess.Write,
            FileShare.ReadWrite,
            bufferSize: 4096,
            FileOptions.SequentialScan);

        try
        {
            return new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
            {
                AutoFlush = true
            };
        }
        catch (Exception)
        {
            stream.Dispose();
            throw;
        }
    }

    private static string FormatEntry(
        DateTimeOffset timestamp,
        string level,
        string? message,
        Exception? exception)
    {
        var content = new StringBuilder(message ?? string.Empty);

        if (exception is not null)
        {
            if (content.Length > 0)
            {
                content.Append(Environment.NewLine);
            }

            content.Append(exception);
        }

        var formattedTimestamp = timestamp.ToString(
            "yyyy-MM-dd HH:mm:ss.fff",
            CultureInfo.InvariantCulture);

        return $"[{formattedTimestamp}] [{level}] {content}{Environment.NewLine}";
    }

    private void CloseWriter()
    {
        var writer = _writer;
        _writer = null;
        _writerDate = null;

        if (writer is null)
        {
            return;
        }

        try
        {
            writer.Dispose();
        }
        catch (Exception)
        {
            // Logging must never propagate file-system failures.
        }
    }
}

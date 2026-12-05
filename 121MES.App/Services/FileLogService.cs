using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Channels;
using Mes121.Contracts.Logging;

namespace Mes121.App.Services;

/// <summary>
/// 提供线程安全、异步落盘的公共系统日志服务。
/// </summary>
/// <remarks>
/// 日志按旧版系统日志格式写入
/// <c>Logs/yyyy-MM-dd/[机器编号_]系统日志_yyyyMMdd.csv</c>。
/// 文件使用 GB2312、CRLF、四列及尾逗号。调用线程只负责入队，
/// 后台任务按顺序写入；写入失败不会传播到调用方。
/// </remarks>
public sealed class FileLogService : ILogService, IDisposable, IAsyncDisposable
{
    private const string DefaultLogDirectoryName = "Logs";
    private const string DefaultSource = "系统";
    private const string InfoLevel = "信息";
    private const string AlarmLevel = "报警";
    private const string ErrorLevel = "错误";
    private const string LegacyHeader = "时间,类型,描述,来源,";
    private const string LegacyNewLine = "\r\n";

    private static readonly Encoding LegacyEncoding = CreateLegacyEncoding();

    private readonly object _lifecycleLock = new();
    private readonly Channel<LogEntry> _queue;
    private readonly Task _writerTask;
    private readonly string _logDirectory;
    private readonly string _machineNumber;
    private readonly string _defaultSource;

    private StreamWriter? _writer;
    private DateOnly? _writerDate;
    private bool _disposed;

    /// <summary>
    /// 创建文件日志服务。
    /// </summary>
    /// <param name="logDirectory">可选的日志根目录；默认使用程序目录下的 Logs。</param>
    /// <param name="machineNumber">
    /// 可选的文件名前缀；未指定时使用当前计算机名，传空字符串时不添加前缀。
    /// </param>
    /// <param name="defaultSource">未显式指定来源时使用的日志来源。</param>
    public FileLogService(
        string? logDirectory = null,
        string? machineNumber = null,
        string? defaultSource = null)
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

        _machineNumber = NormalizeFilePart(machineNumber ?? Environment.MachineName);
        _defaultSource = string.IsNullOrWhiteSpace(defaultSource)
            ? DefaultSource
            : NormalizeCsvField(defaultSource);

        _queue = Channel.CreateUnbounded<LogEntry>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });
        _writerTask = Task.Run(ProcessQueueAsync);
    }

    /// <summary>
    /// 获取实际使用的日志根目录；路径无效时为空字符串。
    /// </summary>
    public string LogDirectory => _logDirectory;

    /// <inheritdoc />
    public void Info(string message)
    {
        Enqueue(InfoLevel, message, _defaultSource, null);
    }

    /// <inheritdoc />
    public void Info(string message, string source)
    {
        Enqueue(InfoLevel, message, source, null);
    }

    /// <inheritdoc />
    public void Alarm(string message)
    {
        Enqueue(AlarmLevel, message, _defaultSource, null);
    }

    /// <inheritdoc />
    public void Alarm(string message, string source)
    {
        Enqueue(AlarmLevel, message, source, null);
    }

    /// <inheritdoc />
    public void Error(string message)
    {
        Enqueue(ErrorLevel, message, _defaultSource, null);
    }

    /// <inheritdoc />
    public void Error(string message, string source)
    {
        Enqueue(ErrorLevel, message, source, null);
    }

    /// <inheritdoc />
    public void Error(Exception exception)
    {
        Enqueue(
            ErrorLevel,
            exception?.Message ?? string.Empty,
            _defaultSource,
            exception);
    }

    /// <inheritdoc />
    public void Error(Exception exception, string source)
    {
        Enqueue(
            ErrorLevel,
            exception?.Message ?? string.Empty,
            source,
            exception);
    }

    /// <inheritdoc />
    public void Error(string message, Exception exception)
    {
        Enqueue(ErrorLevel, message, _defaultSource, exception);
    }

    /// <inheritdoc />
    public void Error(string message, Exception exception, string source)
    {
        Enqueue(ErrorLevel, message, source, exception);
    }

    /// <summary>
    /// 停止接收新日志，并等待所有已入队日志写完。
    /// </summary>
    public void Dispose()
    {
        var writerTask = BeginDispose();
        if (writerTask is null)
        {
            return;
        }

        try
        {
            writerTask.GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // 日志释放失败不能影响应用退出。
        }
    }

    /// <summary>
    /// 异步停止接收新日志，并等待所有已入队日志写完。
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        var writerTask = BeginDispose();
        if (writerTask is null)
        {
            return;
        }

        try
        {
            await writerTask.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 日志释放失败不能影响应用退出。
        }
    }

    private void Enqueue(
        string level,
        string? message,
        string? source,
        Exception? exception)
    {
        if (_logDirectory.Length == 0)
        {
            return;
        }

        LogEntry entry;
        try
        {
            var timestamp = DateTimeOffset.Now;
            entry = new LogEntry(
                timestamp,
                FormatRecord(timestamp, level, message, source, exception));
        }
        catch (Exception)
        {
            return;
        }

        lock (_lifecycleLock)
        {
            if (_disposed)
            {
                return;
            }

            _queue.Writer.TryWrite(entry);
        }
    }

    private async Task ProcessQueueAsync()
    {
        try
        {
            await foreach (var entry in _queue.Reader
                               .ReadAllAsync()
                               .ConfigureAwait(false))
            {
                try
                {
                    await WriteEntryAsync(entry).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    await CloseWriterAsync().ConfigureAwait(false);
                }
            }
        }
        catch (Exception)
        {
            // 后台写入任务不得使进程崩溃。
        }
        finally
        {
            await CloseWriterAsync().ConfigureAwait(false);
        }
    }

    private async Task WriteEntryAsync(LogEntry entry)
    {
        var entryDate = DateOnly.FromDateTime(entry.Timestamp.DateTime);
        var writer = await GetWriterAsync(entryDate).ConfigureAwait(false);

        await writer.WriteAsync(LegacyNewLine + entry.Content).ConfigureAwait(false);
        await writer.FlushAsync().ConfigureAwait(false);
    }

    private async Task<StreamWriter> GetWriterAsync(DateOnly date)
    {
        if (_writer is not null && _writerDate == date)
        {
            return _writer;
        }

        await CloseWriterAsync().ConfigureAwait(false);

        var dateDirectory = Path.Combine(
            _logDirectory,
            date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(dateDirectory);

        var prefix = _machineNumber.Length == 0 ? string.Empty : $"{_machineNumber}_";
        var fileName =
            $"{prefix}系统日志_{date.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.csv";
        var filePath = Path.Combine(dateDirectory, fileName);

        var stream = new FileStream(
            filePath,
            FileMode.Append,
            FileAccess.Write,
            FileShare.ReadWrite,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        try
        {
            var shouldWriteHeader = stream.Length == 0;
            var writer = new StreamWriter(stream, LegacyEncoding, bufferSize: 4096)
            {
                AutoFlush = false,
                NewLine = LegacyNewLine
            };

            try
            {
                if (shouldWriteHeader)
                {
                    await writer.WriteAsync(LegacyHeader).ConfigureAwait(false);
                }

                _writer = writer;
                _writerDate = date;
                return writer;
            }
            catch (Exception)
            {
                await writer.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }
        catch (Exception)
        {
            stream.Dispose();
            throw;
        }
    }

    private async Task CloseWriterAsync()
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
            await writer.FlushAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 关闭阶段仍需继续释放句柄。
        }

        try
        {
            await writer.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 日志释放失败不能影响应用退出。
        }
    }

    private Task? BeginDispose()
    {
        lock (_lifecycleLock)
        {
            if (_disposed)
            {
                return null;
            }

            _disposed = true;
            _queue.Writer.TryComplete();
            return _writerTask;
        }
    }

    private static string FormatRecord(
        DateTimeOffset timestamp,
        string level,
        string? message,
        string? source,
        Exception? exception)
    {
        var description = new StringBuilder(message ?? string.Empty);

        if (exception is not null)
        {
            if (description.Length > 0)
            {
                description.Append(LegacyNewLine);
            }

            description.Append(GetFullExceptionText(exception));
        }

        var formattedTimestamp = timestamp.ToString(
            "HH:mm:ss:fff",
            CultureInfo.InvariantCulture);
        var formattedSource = string.IsNullOrWhiteSpace(source)
            ? DefaultSource
            : source;

        return string.Join(
            ',',
            formattedTimestamp,
            NormalizeCsvField(level),
            NormalizeCsvField(description.ToString()),
            NormalizeCsvField(formattedSource),
            string.Empty);
    }

    private static string GetFullExceptionText(Exception exception)
    {
        try
        {
            return exception.ToString();
        }
        catch (Exception)
        {
            return $"{exception.GetType().FullName}: {exception.Message}";
        }
    }

    private static string NormalizeCsvField(string value)
    {
        // 旧版 ALogHelper 在写系统日志前把 ASCII 逗号替换为中文逗号。
        return value.Replace(',', '，');
    }

    private static string NormalizeFilePart(string value)
    {
        var normalized = value.Trim();
        foreach (var invalidCharacter in Path.GetInvalidFileNameChars())
        {
            normalized = normalized.Replace(invalidCharacter, '_');
        }

        return normalized.TrimEnd('.', ' ');
    }

    private static Encoding CreateLegacyEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding("gb2312");
    }

    private readonly record struct LogEntry(
        DateTimeOffset Timestamp,
        string Content);
}

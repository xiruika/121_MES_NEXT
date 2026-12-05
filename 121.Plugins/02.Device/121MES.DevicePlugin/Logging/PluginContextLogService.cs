using Mes121.Contracts;
using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Logging;

/// <summary>
/// 将通讯服务日志写入插件宿主上下文。
/// </summary>
internal sealed class PluginContextLogService : ILogService
{
    private IPluginContext? _context;

    /// <summary>
    /// 更新宿主上下文。上下文为空时日志调用不会中断通讯流程。
    /// </summary>
    public void SetContext(IPluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Volatile.Write(ref _context, context);
    }

    /// <inheritdoc />
    public void Info(string message)
    {
        GetContext()?.LogInfo(message);
    }

    /// <inheritdoc />
    public void Info(string message, string source)
    {
        GetContext()?.LogInfo(FormatSource(message, source));
    }

    /// <inheritdoc />
    public void Alarm(string message)
    {
        GetContext()?.LogInfo($"[报警] {message}");
    }

    /// <inheritdoc />
    public void Alarm(string message, string source)
    {
        GetContext()?.LogInfo(
            $"[报警] {FormatSource(message, source)}");
    }

    /// <inheritdoc />
    public void Error(string message)
    {
        GetContext()?.LogError(message);
    }

    /// <inheritdoc />
    public void Error(string message, string source)
    {
        GetContext()?.LogError(FormatSource(message, source));
    }

    /// <inheritdoc />
    public void Error(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        GetContext()?.LogError(exception.Message, exception);
    }

    /// <inheritdoc />
    public void Error(Exception exception, string source)
    {
        ArgumentNullException.ThrowIfNull(exception);
        GetContext()?.LogError(
            FormatSource(exception.Message, source),
            exception);
    }

    /// <inheritdoc />
    public void Error(string message, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        GetContext()?.LogError(message, exception);
    }

    /// <inheritdoc />
    public void Error(
        string message,
        Exception exception,
        string source)
    {
        ArgumentNullException.ThrowIfNull(exception);
        GetContext()?.LogError(FormatSource(message, source), exception);
    }

    private IPluginContext? GetContext()
        => Volatile.Read(ref _context);

    private static string FormatSource(string message, string source)
        => string.IsNullOrWhiteSpace(source)
            ? message
            : $"[{source}] {message}";
}

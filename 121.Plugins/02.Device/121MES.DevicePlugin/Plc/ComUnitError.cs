namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 记录通讯单元最近一次操作错误。
/// </summary>
public sealed record ComUnitError
{
    /// <summary>
    /// 初始化通讯单元错误。
    /// </summary>
    /// <param name="operation">发生错误的操作。</param>
    /// <param name="exception">原始异常。</param>
    /// <param name="occurredAt">错误发生时间。</param>
    public ComUnitError(
        ComUnitOperation operation,
        Exception exception,
        DateTimeOffset occurredAt)
    {
        ArgumentNullException.ThrowIfNull(exception);

        if (!Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(
                nameof(operation),
                operation,
                "通讯单元操作类型无效。");
        }

        Operation = operation;
        Exception = exception;
        OccurredAt = occurredAt;
    }

    /// <summary>
    /// 获取发生错误的操作。
    /// </summary>
    public ComUnitOperation Operation { get; }

    /// <summary>
    /// 获取原始异常。
    /// </summary>
    public Exception Exception { get; }

    /// <summary>
    /// 获取错误发生时间。
    /// </summary>
    public DateTimeOffset OccurredAt { get; }
}

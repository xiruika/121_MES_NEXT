namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 为 DevicePlugin 通讯单元提供统一的地址、启停、状态和错误处理模型。
/// </summary>
public abstract class ComUnit : IPlcCommunicationUnit
{
    private readonly IReadOnlyList<ComUnitAddressConfiguration> _addresses;
    private int _isEnabled;
    private int _state = (int)ComUnitRuntimeState.Idle;
    private ComUnitError? _lastError;

    /// <summary>
    /// 初始化通讯单元。
    /// </summary>
    /// <param name="key">用于注册的稳定字符串键，不参与执行顺序排序。</param>
    /// <param name="name">通讯单元名称。</param>
    /// <param name="addresses">地址配置集合。</param>
    /// <param name="isEnabled">初始启用状态。</param>
    protected ComUnit(
        string key,
        string name,
        IEnumerable<ComUnitAddressConfiguration>? addresses = null,
        bool isEnabled = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var configuredAddresses = addresses?.ToArray() ?? [];
        var addressNames = new HashSet<string>(StringComparer.Ordinal);

        foreach (var address in configuredAddresses)
        {
            if (address is null)
            {
                throw new ArgumentException(
                    "地址配置集合不能包含 null。",
                    nameof(addresses));
            }

            if (!addressNames.Add(address.Name))
            {
                throw new ArgumentException(
                    $"地址配置 '{address.Name}' 已被添加。",
                    nameof(addresses));
            }
        }

        Key = key;
        Name = name;
        _addresses = Array.AsReadOnly(configuredAddresses);
        _isEnabled = isEnabled ? 1 : 0;
    }

    /// <inheritdoc />
    public string Key { get; }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public bool IsEnabled
    {
        get => Volatile.Read(ref _isEnabled) != 0;
        set => Volatile.Write(ref _isEnabled, value ? 1 : 0);
    }

    /// <inheritdoc />
    public IReadOnlyList<ComUnitAddressConfiguration> Addresses =>
        _addresses;

    /// <inheritdoc />
    public ComUnitRuntimeState State =>
        (ComUnitRuntimeState)Volatile.Read(ref _state);

    /// <inheritdoc />
    public ComUnitError? LastError => Volatile.Read(ref _lastError);

    /// <summary>
    /// 安装地址配置；地址名前缀匹配与设备地址转换由具体通讯单元负责。
    /// </summary>
    /// <param name="name">地址键。</param>
    /// <returns>匹配的地址配置；不存在时为 null。</returns>
    public ComUnitAddressConfiguration? FindAddress(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        foreach (var address in _addresses)
        {
            if (string.Equals(
                    address.Name,
                    name,
                    StringComparison.Ordinal))
            {
                return address;
            }
        }

        return null;
    }

    /// <inheritdoc />
    public async ValueTask ExecuteAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!IsEnabled || State == ComUnitRuntimeState.Stopped)
        {
            return;
        }

        SetState(ComUnitRuntimeState.Running);

        try
        {
            await ExecuteCoreAsync(cancellationToken)
                .ConfigureAwait(false);
            MarkSucceeded();
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            SetState(ComUnitRuntimeState.Idle);
            throw;
        }
        catch (Exception exception)
        {
            MarkFaulted(ComUnitOperation.Execute, exception);
            throw;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// 与旧 ComUnit.Enable 语义一致，禁用只阻止 Execute；已经排队的写回仍可完成握手。
    /// </remarks>
    public async ValueTask WriteAsync(
        string result,
        string[] data,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(data);
        cancellationToken.ThrowIfCancellationRequested();

        if (State == ComUnitRuntimeState.Stopped)
        {
            return;
        }

        SetState(ComUnitRuntimeState.Running);

        try
        {
            await WriteCoreAsync(result, data, cancellationToken)
                .ConfigureAwait(false);
            MarkSucceeded();
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            SetState(ComUnitRuntimeState.Idle);
            throw;
        }
        catch (Exception exception)
        {
            MarkFaulted(ComUnitOperation.Write, exception);
            throw;
        }
    }

    /// <inheritdoc />
    public async ValueTask StopAsync(
        CancellationToken cancellationToken)
    {
        if (State == ComUnitRuntimeState.Stopped)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        SetState(ComUnitRuntimeState.Stopped);

        try
        {
            await StopCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            Volatile.Write(
                ref _lastError,
                new ComUnitError(
                    ComUnitOperation.Stop,
                    exception,
                    DateTimeOffset.UtcNow));
            throw;
        }
    }

    /// <summary>
    /// 执行一次通讯单元读取或信号处理。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    protected abstract ValueTask ExecuteCoreAsync(
        CancellationToken cancellationToken);

    /// <summary>
    /// 写回通讯单元结果。
    /// </summary>
    /// <param name="result">需要写回的结果。</param>
    /// <param name="data">需要写回的数据。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    protected abstract ValueTask WriteCoreAsync(
        string result,
        string[] data,
        CancellationToken cancellationToken);

    /// <summary>
    /// 释放具体通讯单元持有的资源。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    protected virtual ValueTask StopCoreAsync(
        CancellationToken cancellationToken)
        => ValueTask.CompletedTask;

    private void MarkSucceeded()
    {
        Volatile.Write(ref _lastError, null);
        SetState(ComUnitRuntimeState.Idle);
    }

    private void MarkFaulted(
        ComUnitOperation operation,
        Exception exception)
    {
        Volatile.Write(
            ref _lastError,
            new ComUnitError(operation, exception, DateTimeOffset.UtcNow));
        SetState(ComUnitRuntimeState.Faulted);
    }

    private void SetState(ComUnitRuntimeState state)
    {
        Volatile.Write(ref _state, (int)state);
    }
}

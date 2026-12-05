namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 保存显式注册的通讯单元，并严格按注册顺序执行。
/// </summary>
public sealed class ComUnitRegistry : IAsyncDisposable
{
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly object _syncRoot = new();
    private readonly List<ComUnitRegistration> _registrations = [];
    private readonly HashSet<string> _registeredKeys =
        new(StringComparer.Ordinal);

    private bool _stopped;
    private int _disposeRequested;

    /// <summary>
    /// 按给定配置列表顺序注册通讯单元。
    /// </summary>
    /// <param name="units">按执行顺序排列的通讯单元。</param>
    public void RegisterRange(IEnumerable<IPlcCommunicationUnit> units)
    {
        ArgumentNullException.ThrowIfNull(units);
        ThrowIfDisposed();

        var unitArray = units.ToArray();
        var newKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var unit in unitArray)
        {
            ValidateUnit(unit, nameof(units));

            if (!newKeys.Add(unit.Key))
            {
                throw new ArgumentException(
                    $"通讯单元键 '{unit.Key}' 在注册列表中重复。",
                    nameof(units));
            }
        }

        lock (_syncRoot)
        {
            ThrowIfStopped();

            foreach (var key in newKeys)
            {
                if (_registeredKeys.Contains(key))
                {
                    throw new ArgumentException(
                        $"通讯单元键 '{key}' 已被注册。",
                        nameof(units));
                }
            }

            foreach (var unit in unitArray)
            {
                _registrations.Add(
                    new ComUnitRegistration(
                        _registrations.Count,
                        unit));
                _registeredKeys.Add(unit.Key);
            }
        }
    }

    /// <summary>
    /// 在配置列表末尾注册一个通讯单元。
    /// </summary>
    /// <param name="unit">要注册的通讯单元。</param>
    public void Register(IPlcCommunicationUnit unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        RegisterRange([unit]);
    }

    /// <summary>
    /// 获取按实际执行顺序排列的只读快照。
    /// </summary>
    public IReadOnlyList<ComUnitRegistration> GetExecutionOrder()
    {
        lock (_syncRoot)
        {
            return _registrations.ToArray();
        }
    }

    /// <summary>
    /// 按注册顺序执行所有已启用通讯单元。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDisposed();

        await _operationGate.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            ComUnitRegistration[] registrations;

            lock (_syncRoot)
            {
                if (_stopped)
                {
                    return;
                }

                registrations = _registrations.ToArray();
            }

            foreach (var registration in registrations)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var unit = registration.Unit;
                if (!unit.IsEnabled)
                {
                    continue;
                }

                try
                {
                    await unit.ExecuteAsync(cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                    when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                    // 单个通讯单元的错误由单元自身记录；其余单元继续执行。
                }
            }
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <summary>
    /// 按注册顺序停止所有通讯单元。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await _operationGate.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            ComUnitRegistration[] registrations;

            lock (_syncRoot)
            {
                if (_stopped)
                {
                    return;
                }

                _stopped = true;
                registrations = _registrations.ToArray();
            }

            var failures = new List<Exception>();

            foreach (var registration in registrations)
            {
                try
                {
                    await registration.Unit
                        .StopAsync(CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    failures.Add(exception);
                }
            }

            if (failures.Count > 0)
            {
                throw new AggregateException(
                    "一个或多个通讯单元停止失败。",
                    failures);
            }
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeRequested, 1) != 0)
        {
            return;
        }

        try
        {
            await StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Dispose();
        }
    }

    private static void ValidateUnit(
        IPlcCommunicationUnit? unit,
        string parameterName)
    {
        if (unit is null)
        {
            throw new ArgumentException(
                "通讯单元列表不能包含 null。",
                parameterName);
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(unit.Key);
    }

    private void ThrowIfStopped()
    {
        if (_stopped)
        {
            throw new InvalidOperationException(
                "通讯单元注册表已停止，不能继续注册或执行。");
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            Volatile.Read(ref _disposeRequested) != 0,
            this);
    }
}

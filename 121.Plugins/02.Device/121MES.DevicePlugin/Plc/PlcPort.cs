using System.Collections.Concurrent;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 表示一个同时包含连接和串行通讯单元的 PLC 端口。
/// </summary>
public sealed class PlcPort : IAsyncDisposable
{
    private readonly PlcPortOptions _options;
    private readonly PlcConnectionService _connectionService;
    private readonly SemaphoreSlim _portGate = new(1, 1);
    private readonly object _unitsSyncRoot = new();
    private readonly ConcurrentQueue<PlcWriteRequest> _writeQueue = new();

    private IPlcCommunicationUnit[] _communicationUnits = [];
    private int _disposeRequested;

    /// <summary>
    /// 初始化 PLC 端口。
    /// </summary>
    /// <param name="options">端口配置。</param>
    /// <param name="clientFactory">PLC 客户端工厂。</param>
    /// <param name="connectionService">连接服务。</param>
    internal PlcPort(
        PlcPortOptions options,
        PlcConnectionService connectionService)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(connectionService);

        options.Validate();

        _options = options;
        _connectionService = connectionService;
        _connectionService.ConnectionStateChanged +=
            OnConnectionStateChanged;
        _connectionService.ClientMessageReceived +=
            OnClientMessageReceived;
    }

    /// <summary>
    /// 当端口连接状态变化时发生。
    /// </summary>
    public event EventHandler<PlcConnectionStateChangedEventArgs>?
        ConnectionStateChanged;

    /// <summary>
    /// 当端口收到 PLC 客户端消息时发生。
    /// </summary>
    public event EventHandler<PlcClientMessageEventArgs>?
        ClientMessageReceived;

    /// <summary>
    /// 获取端口名称。
    /// </summary>
    public string Name => _options.Name;

    /// <summary>
    /// 获取端口用途。
    /// </summary>
    public PlcPortKind Kind => _options.Kind;

    /// <summary>
    /// 获取轮询周期。
    /// </summary>
    public TimeSpan PollInterval => _options.PollInterval;

    /// <summary>
    /// 获取当前连接状态。
    /// </summary>
    public PlcConnectionState State => _connectionService.State;

    /// <summary>
    /// 替换端口通讯单元并保留给定顺序。
    /// </summary>
    /// <remarks>
    /// 同一通讯单元实例应由一个端口独占，读写串行边界属于该端口。
    /// </remarks>
    /// <param name="communicationUnits">按执行顺序排列的通讯单元。</param>
    public void ReplaceCommunicationUnits(
        IEnumerable<IPlcCommunicationUnit> communicationUnits)
    {
        ArgumentNullException.ThrowIfNull(communicationUnits);

        var units = communicationUnits.ToArray();
        var distinctUnits = new HashSet<IPlcCommunicationUnit>(
            ReferenceEqualityComparer.Instance);

        foreach (var unit in units)
        {
            if (unit is null)
            {
                throw new ArgumentException(
                    "通讯单元集合不能包含 null。",
                    nameof(communicationUnits));
            }

            if (!distinctUnits.Add(unit))
            {
                throw new ArgumentException(
                    $"通讯单元 '{unit.Name}' 已被添加。",
                    nameof(communicationUnits));
            }
        }

        lock (_unitsSyncRoot)
        {
            _communicationUnits = units;
        }
    }

    /// <summary>
    /// 按旧端口行为将写回任务加入 FIFO 队列。
    /// </summary>
    /// <remarks>
    /// 写回仅在 ProcessCycleAsync 持有端口级 _portGate 时执行，
    /// 因此与同一端口的 ExecuteAsync 串行。
    /// </remarks>
    /// <param name="communicationUnit">执行写回的通讯单元。</param>
    /// <param name="result">需要写回的结果。</param>
    /// <param name="data">需要写回的数据。</param>
    public void QueueWrite(
        IPlcCommunicationUnit communicationUnit,
        string result,
        string[] data)
    {
        ArgumentNullException.ThrowIfNull(communicationUnit);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(data);

        _writeQueue.Enqueue(
            new PlcWriteRequest(communicationUnit, result, data));
    }

    /// <summary>
    /// 异步建立连接。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>连接是否成功。</returns>
    public async Task<bool> ConnectAsync(
        CancellationToken cancellationToken)
    {
        await _portGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            ThrowIfDisposed();
            return await _connectionService
                .ConnectAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _portGate.Release();
        }
    }

    /// <summary>
    /// 异步断开连接。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task DisconnectAsync(CancellationToken cancellationToken)
    {
        await _portGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (State != PlcConnectionState.Disposed)
            {
                await _connectionService
                    .DisconnectAsync(cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            _portGate.Release();
        }
    }

    /// <summary>
    /// 异步执行一次重连。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>重连是否成功。</returns>
    public async Task<bool> ReconnectAsync(
        CancellationToken cancellationToken)
    {
        await _portGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            ThrowIfDisposed();
            return await _connectionService
                .ReconnectAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _portGate.Release();
        }
    }

    /// <summary>
    /// 执行一次完整轮询周期。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task ProcessCycleAsync(
        CancellationToken cancellationToken)
    {
        await _portGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            ThrowIfDisposed();

            var connected = await _connectionService
                .EnsureConnectedAsync(cancellationToken)
                .ConfigureAwait(false);

            if (!connected)
            {
                return;
            }

            IPlcCommunicationUnit[] units;
            lock (_unitsSyncRoot)
            {
                units = _communicationUnits;
            }

            // _portGate 覆盖本端口的 Execute 和随后 FIFO Write；
            // 同一端口内通讯单元不会发生读写并发，不同端口使用独立 gate。
            // 保留旧 EndPort.Execute 的固定注册顺序。
            foreach (var unit in units)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await unit.ExecuteAsync(cancellationToken)
                    .ConfigureAwait(false);
            }

            // 保留旧 ExecuteUnitQueue 的 FIFO 写回顺序。
            while (_writeQueue.TryDequeue(out var writeRequest))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await writeRequest.CommunicationUnit.WriteAsync(
                        writeRequest.WriteResult,
                        writeRequest.Data,
                        cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            _portGate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeRequested, 1) != 0)
        {
            return;
        }

        await _portGate.WaitAsync().ConfigureAwait(false);

        try
        {
            _connectionService.ConnectionStateChanged -=
                OnConnectionStateChanged;
            _connectionService.ClientMessageReceived -=
                OnClientMessageReceived;
            await _connectionService.DisposeAsync().ConfigureAwait(false);

            while (_writeQueue.TryDequeue(out _))
            {
            }
        }
        finally
        {
            _portGate.Release();
            _portGate.Dispose();
        }
    }

    private void OnConnectionStateChanged(
        object? sender,
        PlcConnectionStateChangedEventArgs eventArgs)
    {
        ConnectionStateChanged?.Invoke(this, eventArgs);
    }

    private void OnClientMessageReceived(
        object? sender,
        PlcClientMessageEventArgs eventArgs)
    {
        ClientMessageReceived?.Invoke(this, eventArgs);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            Volatile.Read(ref _disposeRequested) != 0,
            this);
    }

    private sealed record PlcWriteRequest(
        IPlcCommunicationUnit CommunicationUnit,
        string WriteResult,
        string[] Data);
}

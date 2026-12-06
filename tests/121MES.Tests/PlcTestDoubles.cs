using Mes121.Contracts.Logging;
using Mes121.DevicePlugin.Plc;
using PLC;

namespace Mes121.Tests;

internal sealed class RecordingLogService : ILogService
{
    private readonly object _syncRoot = new();
    private readonly List<string> _infoMessages = [];
    private readonly List<string> _alarmMessages = [];
    private readonly List<string> _errorMessages = [];

    public IReadOnlyList<string> InfoMessages
    {
        get
        {
            lock (_syncRoot)
            {
                return _infoMessages.ToArray();
            }
        }
    }

    public IReadOnlyList<string> AlarmMessages
    {
        get
        {
            lock (_syncRoot)
            {
                return _alarmMessages.ToArray();
            }
        }
    }

    public IReadOnlyList<string> ErrorMessages
    {
        get
        {
            lock (_syncRoot)
            {
                return _errorMessages.ToArray();
            }
        }
    }

    public void Info(string message)
        => Add(_infoMessages, message);

    public void Info(string message, string source)
        => Add(_infoMessages, Format(message, source));

    public void Alarm(string message)
        => Add(_alarmMessages, message);

    public void Alarm(string message, string source)
        => Add(_alarmMessages, Format(message, source));

    public void Error(string message)
        => Add(_errorMessages, message);

    public void Error(string message, string source)
        => Add(_errorMessages, Format(message, source));

    public void Error(Exception exception)
        => Add(_errorMessages, exception.Message);

    public void Error(Exception exception, string source)
        => Add(_errorMessages, Format(exception.Message, source));

    public void Error(string message, Exception exception)
        => Add(
            _errorMessages,
            $"{message} | {exception.GetType().Name}: {exception.Message}");

    public void Error(
        string message,
        Exception exception,
        string source)
        => Add(
            _errorMessages,
            Format(
                $"{message} | {exception.GetType().Name}: {exception.Message}",
                source));

    private void Add(List<string> messages, string message)
    {
        lock (_syncRoot)
        {
            messages.Add(message);
        }
    }

    private static string Format(string message, string source)
        => string.IsNullOrWhiteSpace(source)
            ? message
            : $"[{source}] {message}";
}

internal sealed class FakePlcClient : IPlcClient
{
    private int _isConnected;
    private int _connectCount;
    private int _reconnectCount;
    private int _disconnectCount;
    private int _disposeCount;
	private int _disposed;
	private int _readCount;
	private int _writeCount;

    public FakePlcClient()
    {
        ConnectHandler = cancellationToken =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            IsConnected = true;
            return Task.FromResult(true);
        };
        ReconnectHandler = cancellationToken =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            IsConnected = true;
            return Task.FromResult(true);
        };
        GetConnectedStateHandler = cancellationToken =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(IsConnected);
        };
		  ReadHandler = static (_, _) =>
			  Task.FromResult(new PlcReadResult(false));
		  WriteHandler = static (_, _, _) =>
			  Task.FromResult(false);
    }

    public event EventHandler<PlcClientMessageEventArgs>? MessageReceived;

    public bool IsConnected
    {
        get => Volatile.Read(ref _isConnected) != 0;
        set => Volatile.Write(ref _isConnected, value ? 1 : 0);
    }

    public int ConnectCount => Volatile.Read(ref _connectCount);

    public int ReconnectCount => Volatile.Read(ref _reconnectCount);

    public int DisconnectCount => Volatile.Read(ref _disconnectCount);

    public int DisposeCount => Volatile.Read(ref _disposeCount);

	public int ReadCount => Volatile.Read(ref _readCount);

	public int WriteCount => Volatile.Read(ref _writeCount);

    public int MessageSubscriberCount
        => MessageReceived?.GetInvocationList().Length ?? 0;

    public Func<CancellationToken, Task<bool>> ConnectHandler { get; set; }

    public Func<CancellationToken, Task<bool>> ReconnectHandler { get; set; }

    public Func<CancellationToken, Task<bool>> GetConnectedStateHandler
        { get; set; }

	public Func<AddrInfo, CancellationToken, Task<PlcReadResult>>
		ReadHandler
		{ get; set; }

	public Func<AddrInfo, string, CancellationToken, Task<bool>>
		WriteHandler
		{ get; set; }

    public Func<CancellationToken, Task>? DisconnectHandler { get; set; }

    public Func<ValueTask>? DisposeHandler { get; set; }

    public Task<bool> ConnectAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        Interlocked.Increment(ref _connectCount);
        return ConnectHandler(cancellationToken);
    }

    public Task<bool> ReconnectAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        Interlocked.Increment(ref _reconnectCount);
        return ReconnectHandler(cancellationToken);
    }

    public Task<bool> GetConnectedStateAsync(
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        return GetConnectedStateHandler(cancellationToken);
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        Interlocked.Increment(ref _disconnectCount);
        if (DisconnectHandler is not null)
        {
            await DisconnectHandler(cancellationToken)
                .ConfigureAwait(false);
        }

        IsConnected = false;
    }

	public Task<PlcReadResult> ReadAsync(
		AddrInfo address,
		CancellationToken cancellationToken)
	{
		ThrowIfDisposed();
		Interlocked.Increment(ref _readCount);
		return ReadHandler(address, cancellationToken);
	}

	public Task<bool> WriteAsync(
		AddrInfo address,
		string value,
		CancellationToken cancellationToken)
	{
		ThrowIfDisposed();
		Interlocked.Increment(ref _writeCount);
		return WriteHandler(address, value, cancellationToken);
	}

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Interlocked.Increment(ref _disposeCount);
        IsConnected = false;
        if (DisposeHandler is not null)
        {
            await DisposeHandler().ConfigureAwait(false);
        }
    }

    public void RaiseMessage(
        int type,
        int level,
        string description,
        string source)
    {
        MessageReceived?.Invoke(
            this,
            new PlcClientMessageEventArgs(
                type,
                level,
                description,
                source,
                DateTimeOffset.UtcNow));
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            Volatile.Read(ref _disposed) != 0,
            this);
    }
}

internal sealed class FakePlcClientFactory : IPlcClientFactory
{
    private readonly List<FakePlcClient> _createdClients = [];
    private readonly List<string> _createdPortNames = [];

    public Func<FakePlcClient> ClientFactory { get; set; } =
        static () => new FakePlcClient();

    public Func<string, FakePlcClient>? ClientFactoryByPortName
        { get; set; }

    public IReadOnlyList<FakePlcClient> CreatedClients
    {
        get
        {
            lock (_createdClients)
            {
                return _createdClients.ToArray();
            }
        }
    }

    public FakePlcClient LastClient
    {
        get
        {
            lock (_createdClients)
            {
                return _createdClients[^1];
            }
        }
    }

    public IReadOnlyList<string> CreatedPortNames
    {
        get
        {
            lock (_createdPortNames)
            {
                return _createdPortNames.ToArray();
            }
        }
    }

    public IPlcClient Create(
        string portName,
        PlcConnectionSettings settings)
    {
        var client = ClientFactoryByPortName is null
            ? ClientFactory()
            : ClientFactoryByPortName(portName);
        lock (_createdClients)
        {
            _createdClients.Add(client);
            _createdPortNames.Add(portName);
        }

        return client;
    }
}

internal sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow =
        new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void Advance(TimeSpan duration)
    {
        _utcNow += duration;
    }
}

internal sealed class RecordingCommunicationUnit : ComUnit
{
    private readonly List<string> _calls;

    public RecordingCommunicationUnit(
        string name,
        List<string> calls,
        string? key = null)
        : base(key ?? $"recording.{name}", name)
    {
        _calls = calls;
    }

    public bool ExecuteResult { get; set; } = true;

    public bool WriteResult { get; set; } = true;

    protected override ValueTask<bool> ExecuteCoreAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _calls.Add($"execute:{Name}");
			return ValueTask.FromResult(ExecuteResult);
    }

		protected override ValueTask<bool> WriteCoreAsync(
        string result,
			string[]? data,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _calls.Add($"write:{Name}:{result}");
			return ValueTask.FromResult(WriteResult);
    }

    protected override ValueTask StopCoreAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _calls.Add($"stop:{Name}");
        return ValueTask.CompletedTask;
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Plc;

public sealed class PlcConnectionService : IAsyncDisposable
{
	private readonly IPlcClientFactory _clientFactory;

	private readonly ILogService _logService;

	private readonly TimeProvider _timeProvider;

	private readonly SemaphoreSlim _operationGate = new SemaphoreSlim(1, 1);

	private IPlcClient? _client;

	private int _connectionRequested;

	private int _disposeRequested;

	private int _state = 0;

	private int _reconnectAttempt;

	private DateTimeOffset? _nextReconnectAt;

	public string PortName { get; }

	public PlcConnectionSettings Settings { get; }

	public PlcConnectionState State => (PlcConnectionState)Volatile.Read(in _state);

	public int ReconnectAttempt => Volatile.Read(in _reconnectAttempt);

	public event EventHandler<PlcConnectionStateChangedEventArgs>? ConnectionStateChanged;

	public event EventHandler<PlcClientMessageEventArgs>? ClientMessageReceived;

	public PlcConnectionService(string portName, PlcConnectionSettings settings, IPlcClientFactory clientFactory, ILogService logService, TimeProvider? timeProvider = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(portName, "portName");
		ArgumentNullException.ThrowIfNull(settings, "settings");
		ArgumentNullException.ThrowIfNull(clientFactory, "clientFactory");
		ArgumentNullException.ThrowIfNull(logService, "logService");
		settings.Validate();
		PortName = portName;
		Settings = settings;
		_clientFactory = clientFactory;
		_logService = logService;
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	public async Task<bool> ConnectAsync(CancellationToken cancellationToken)
	{
		List<PlcConnectionStateChangedEventArgs> transitions = new List<PlcConnectionStateChangedEventArgs>();
		bool connected = false;
		await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			try
			{
				ThrowIfDisposed();
				Volatile.Write(ref _connectionRequested, 1);
				connected = await ConnectCoreAsync(cancellationToken, transitions).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				await ReleaseClientAsync().ConfigureAwait(continueOnCapturedContext: false);
				AddTransition(transitions, PlcConnectionState.Disconnected, null);
				SafeLogInfo("端口连接已取消。");
				throw;
			}
			catch (Exception exception)
			{
				AddTransition(transitions, PlcConnectionState.Faulted, exception);
				SafeLogError("端口连接异常。", exception);
				await ReleaseClientAsync().ConfigureAwait(continueOnCapturedContext: false);
			}
			return connected;
		}
		finally
		{
			_operationGate.Release();
			PublishTransitions(transitions);
		}
	}

	public async Task DisconnectAsync(CancellationToken cancellationToken)
	{
		List<PlcConnectionStateChangedEventArgs> transitions = new List<PlcConnectionStateChangedEventArgs>();
		await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			if (State != PlcConnectionState.Disposed)
			{
				Volatile.Write(ref _connectionRequested, 0);
				await ReleaseClientAsync().ConfigureAwait(continueOnCapturedContext: false);
				AddTransition(transitions, PlcConnectionState.Disconnected, null);
			}
		}
		finally
		{
			_operationGate.Release();
			PublishTransitions(transitions);
		}
	}

	public async Task<bool> ReconnectAsync(CancellationToken cancellationToken)
	{
		List<PlcConnectionStateChangedEventArgs> transitions = new List<PlcConnectionStateChangedEventArgs>();
		bool connected = false;
		await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			ThrowIfDisposed();
			if (Volatile.Read(in _connectionRequested) == 0 || _client == null)
			{
				AddTransition(transitions, PlcConnectionState.Disconnected, null);
				return false;
			}
			AddTransition(transitions, PlcConnectionState.Reconnecting, null);
			connected = await _client.ReconnectAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			if (connected)
			{
				MarkReconnectSucceeded(transitions);
			}
			else
			{
				MarkReconnectFailed(transitions, null);
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			await ReleaseClientAsync().ConfigureAwait(continueOnCapturedContext: false);
			ScheduleNextReconnect();
			AddTransition(transitions, PlcConnectionState.Disconnected, null);
			SafeLogInfo("端口重连已取消。");
			throw;
		}
		catch (Exception ex2)
		{
			Exception exception = ex2;
			ScheduleNextReconnect();
			AddTransition(transitions, PlcConnectionState.Faulted, exception);
			SafeLogError("端口主动重连异常。", exception);
		}
		finally
		{
			_operationGate.Release();
			PublishTransitions(transitions);
		}
		return connected;
	}

	public async Task<bool> EnsureConnectedAsync(CancellationToken cancellationToken)
	{
		List<PlcConnectionStateChangedEventArgs> transitions = new List<PlcConnectionStateChangedEventArgs>();
		bool connected = false;
		await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			ThrowIfDisposed();
			if (Volatile.Read(in _connectionRequested) == 0)
			{
				return false;
			}
			if (_client == null)
			{
				connected = await ConnectCoreAsync(cancellationToken, transitions).ConfigureAwait(continueOnCapturedContext: false);
				return connected;
			}
			if (State == PlcConnectionState.Connected)
			{
				connected = await _client.GetConnectedStateAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
				if (connected)
				{
					return true;
				}
				ScheduleNextReconnect();
				AddTransition(transitions, PlcConnectionState.Disconnected, null);
				SafeLogAlarm(PortName + "断开连接！");
				return false;
			}
			if (!CanAttemptReconnect())
			{
				return false;
			}
			int attempt = Interlocked.Increment(ref _reconnectAttempt);
			AddTransition(transitions, PlcConnectionState.Reconnecting, null);
			try
			{
				connected = await _client.ReconnectAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				await ReleaseClientAsync().ConfigureAwait(continueOnCapturedContext: false);
				ScheduleNextReconnect();
				AddTransition(transitions, PlcConnectionState.Disconnected, null);
				SafeLogInfo("端口自动重连已取消。");
				throw;
			}
			catch (Exception exception)
			{
				ScheduleNextReconnect();
				AddTransition(transitions, PlcConnectionState.Faulted, exception);
				if (attempt == 1 || ShouldLogReconnectFailure(attempt))
				{
					SafeLogError($"{PortName}重连失败({attempt}次)！", exception);
				}
				return false;
			}
			if (connected)
			{
				MarkReconnectSucceeded(transitions);
			}
			else
			{
				MarkReconnectFailed(transitions, null);
				if (ShouldLogReconnectFailure(attempt))
				{
					SafeLogAlarm($"{PortName}重连失败({attempt}次)！");
				}
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			await ReleaseClientAsync().ConfigureAwait(continueOnCapturedContext: false);
			AddTransition(transitions, PlcConnectionState.Disconnected, null);
			throw;
		}
		catch (Exception ex3)
		{
			Exception exception2 = ex3;
			ScheduleNextReconnect();
			AddTransition(transitions, PlcConnectionState.Faulted, exception2);
			SafeLogError("端口连接状态检查异常。", exception2);
		}
		finally
		{
			_operationGate.Release();
			PublishTransitions(transitions);
		}
		return connected;
	}

	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposeRequested, 1) == 0)
		{
			List<PlcConnectionStateChangedEventArgs> transitions = new List<PlcConnectionStateChangedEventArgs>();
			await _operationGate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
			try
			{
				Volatile.Write(ref _connectionRequested, 0);
				await ReleaseClientAsync().ConfigureAwait(continueOnCapturedContext: false);
				AddTransition(transitions, PlcConnectionState.Disposed, null);
			}
			finally
			{
				_operationGate.Release();
			}
			PublishTransitions(transitions);
			_operationGate.Dispose();
		}
	}

	private async Task<bool> ConnectCoreAsync(CancellationToken cancellationToken, ICollection<PlcConnectionStateChangedEventArgs> transitions)
	{
		if (_client == null)
		{
			_client = CreateClient();
		}
		else if (await _client.GetConnectedStateAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false))
		{
			Interlocked.Exchange(ref _reconnectAttempt, 0);
			_nextReconnectAt = null;
			AddTransition(transitions, PlcConnectionState.Connected, null);
			return true;
		}
		AddTransition(transitions, PlcConnectionState.Connecting, null);
		bool connected = await _client.ConnectAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		if (connected)
		{
			Interlocked.Exchange(ref _reconnectAttempt, 0);
			_nextReconnectAt = null;
			AddTransition(transitions, PlcConnectionState.Connected, null);
			SafeLogInfo("端口连接成功。");
		}
		else
		{
			AddTransition(transitions, PlcConnectionState.Disconnected, null);
			SafeLogAlarm("端口连接失败！");
		}
		return connected;
	}

	private IPlcClient CreateClient()
	{
		IPlcClient plcClient = _clientFactory.Create(PortName, Settings);
		plcClient.MessageReceived += OnClientMessageReceived;
		return plcClient;
	}

	private async Task ReleaseClientAsync()
	{
		IPlcClient? client = Interlocked.Exchange(ref _client, null);
		if (client == null)
		{
			return;
		}
		client.MessageReceived -= OnClientMessageReceived;
		try
		{
			await client.DisconnectAsync(CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception exception)
		{
			SafeLogError("关闭 PLC 客户端异常。", exception);
		}
		try
		{
			await client.DisposeAsync().ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception exception2)
		{
			SafeLogError("释放 PLC 客户端异常。", exception2);
		}
	}

	private void MarkReconnectSucceeded(ICollection<PlcConnectionStateChangedEventArgs> transitions)
	{
		Interlocked.Exchange(ref _reconnectAttempt, 0);
		_nextReconnectAt = null;
		AddTransition(transitions, PlcConnectionState.Connected, null);
		SafeLogInfo(PortName + "重连成功！");
	}

	private void MarkReconnectFailed(ICollection<PlcConnectionStateChangedEventArgs> transitions, Exception? exception)
	{
		ScheduleNextReconnect();
		AddTransition(transitions, PlcConnectionState.Disconnected, exception);
	}

	private bool CanAttemptReconnect()
	{
		DateTimeOffset? nextReconnectAt = _nextReconnectAt;
		if (nextReconnectAt is null)
		{
			return true;
		}
		return _timeProvider.GetUtcNow() >= nextReconnectAt.Value;
	}

	private void ScheduleNextReconnect()
	{
		_nextReconnectAt = _timeProvider.GetUtcNow() + PlcLegacyTiming.ReconnectInterval;
	}

	private static bool ShouldLogReconnectFailure(int attempt)
	{
		return attempt > 0 && attempt % 50 == 0;
	}

	private void AddTransition(ICollection<PlcConnectionStateChangedEventArgs> transitions, PlcConnectionState newState, Exception? exception)
	{
		PlcConnectionState plcConnectionState = (PlcConnectionState)Volatile.Read(in _state);
		if (plcConnectionState != newState)
		{
			Volatile.Write(ref _state, (int)newState);
			transitions.Add(new PlcConnectionStateChangedEventArgs(PortName, plcConnectionState, newState, ReconnectAttempt, _timeProvider.GetUtcNow(), exception));
		}
	}

	private void PublishTransitions(IEnumerable<PlcConnectionStateChangedEventArgs> transitions)
	{
		foreach (PlcConnectionStateChangedEventArgs transition in transitions)
		{
			Delegate[]? array = ConnectionStateChanged?.GetInvocationList();
			if (array == null)
			{
				continue;
			}
			Delegate[] array2 = array;
			foreach (Delegate obj in array2)
			{
				try
				{
					((EventHandler<PlcConnectionStateChangedEventArgs>)obj)(this, transition);
				}
				catch (Exception exception)
				{
					SafeLogError("PLC 连接状态通知处理异常。", exception);
				}
			}
		}
	}

	private void OnClientMessageReceived(object? sender, PlcClientMessageEventArgs eventArgs)
	{
		Delegate[]? array = ClientMessageReceived?.GetInvocationList();
		if (array == null)
		{
			return;
		}
		Delegate[] array2 = array;
		foreach (Delegate obj in array2)
		{
			try
			{
				((EventHandler<PlcClientMessageEventArgs>)obj)(this, eventArgs);
			}
			catch (Exception exception)
			{
				SafeLogError("PLC 客户端消息通知处理异常。", exception);
			}
		}
	}

	private void SafeLogInfo(string message)
	{
		try
		{
			_logService.Info(message, PortName);
		}
		catch
		{
		}
	}

	private void SafeLogAlarm(string message)
	{
		try
		{
			_logService.Alarm(message, PortName);
		}
		catch
		{
		}
	}

	private void SafeLogError(string message, Exception exception)
	{
		try
		{
			_logService.Error(message, exception, PortName);
		}
		catch
		{
		}
	}

	private void SafeLogError(string message)
	{
		try
		{
			_logService.Error(message, PortName);
		}
		catch
		{
		}
	}

	private void ThrowIfDisposed()
	{
		ObjectDisposedException.ThrowIf(Volatile.Read(in _disposeRequested) != 0, this);
	}
}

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

	private readonly IPlcClient _client;

	private int _connectionRequested;

	private int _disposeRequested;

	private int _state = 0;

	private int _reconnectAttempt;

	private DateTimeOffset? _nextReconnectAt;

	public string PortName { get; }

	public PlcConnectionSettings Settings { get; }

	public PlcConnectionState State => (PlcConnectionState)Volatile.Read(in _state);

	public int ReconnectAttempt => Volatile.Read(in _reconnectAttempt);

	internal IPlcClient Client => _client;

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
		_client = CreateClient();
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
				await DisconnectClientAsync().ConfigureAwait(continueOnCapturedContext: false);
				AddTransition(transitions, PlcConnectionState.Disconnected, null);
				SafeLogInfo("端口连接已取消。");
				throw;
			}
			catch (Exception exception)
			{
				AddTransition(transitions, PlcConnectionState.Faulted, exception);
				SafeLogError("端口连接异常。", exception);
				await DisconnectClientAsync().ConfigureAwait(continueOnCapturedContext: false);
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
				var disconnectFailure = await DisconnectClientAsync().ConfigureAwait(continueOnCapturedContext: false);
				AddTransition(
					transitions,
					disconnectFailure is null
						? PlcConnectionState.Disconnected
						: PlcConnectionState.Faulted,
					disconnectFailure);
				if (disconnectFailure is not null)
				{
					throw new AggregateException(
						$"PLC 端口 '{PortName}' 断开未完成。",
						disconnectFailure);
				}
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
			if (Volatile.Read(in _connectionRequested) == 0)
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
			await DisconnectClientAsync().ConfigureAwait(continueOnCapturedContext: false);
			ScheduleNextReconnect();
			AddTransition(transitions, PlcConnectionState.Disconnected, null);
			SafeLogInfo("端口重连已取消。");
			throw;
		}
		catch (Exception ex2)
		{
			Exception exception = ex2;
			await DisconnectClientAsync().ConfigureAwait(continueOnCapturedContext: false);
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
				await DisconnectClientAsync().ConfigureAwait(continueOnCapturedContext: false);
				ScheduleNextReconnect();
				AddTransition(transitions, PlcConnectionState.Disconnected, null);
				SafeLogInfo("端口自动重连已取消。");
				throw;
			}
			catch (Exception exception)
			{
				await DisconnectClientAsync().ConfigureAwait(continueOnCapturedContext: false);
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
			await DisconnectClientAsync().ConfigureAwait(continueOnCapturedContext: false);
			AddTransition(transitions, PlcConnectionState.Disconnected, null);
			throw;
		}
		catch (Exception ex3)
		{
			Exception exception2 = ex3;
			await DisconnectClientAsync().ConfigureAwait(continueOnCapturedContext: false);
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
			List<Exception> failures = new List<Exception>();
			List<PlcConnectionStateChangedEventArgs> transitions = new List<PlcConnectionStateChangedEventArgs>();
			await _operationGate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
			try
			{
				Volatile.Write(ref _connectionRequested, 0);
				try
				{
					_client.MessageReceived -= OnClientMessageReceived;
				}
				catch (Exception exception)
				{
					failures.Add(exception);
				}

				var disconnectFailure = await DisconnectClientAsync().ConfigureAwait(continueOnCapturedContext: false);
				if (disconnectFailure is not null)
				{
					failures.Add(disconnectFailure);
				}

				var disposeFailure = await DisposeClientAsync().ConfigureAwait(continueOnCapturedContext: false);
				if (disposeFailure is not null)
				{
					failures.Add(disposeFailure);
				}

				var disposalFailure = failures.Count == 0
					? null
					: new AggregateException(
						$"PLC 端口 '{PortName}' 客户端释放未完成。",
						failures);
				AddTransition(
					transitions,
					disposalFailure is null
						? PlcConnectionState.Disposed
						: PlcConnectionState.Faulted,
					disposalFailure);
			}
			finally
			{
				_operationGate.Release();
			}
			PublishTransitions(transitions);
			_operationGate.Dispose();
			if (failures.Count > 0)
			{
				throw new AggregateException(
					$"PLC 端口 '{PortName}' 客户端释放未完成。",
					failures);
			}
		}
	}

	private async Task<bool> ConnectCoreAsync(CancellationToken cancellationToken, ICollection<PlcConnectionStateChangedEventArgs> transitions)
	{
		if (await _client.GetConnectedStateAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false))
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
		IPlcClient? client = null;
		try
		{
			client = _clientFactory.Create(PortName, Settings)
				?? throw new InvalidOperationException(
					$"PLC 客户端工厂未为端口 '{PortName}' 创建客户端。");
			client.MessageReceived += OnClientMessageReceived;
			return client;
		}
		catch (Exception initializationException)
		{
			if (client is null)
			{
				throw;
			}

			client.MessageReceived -= OnClientMessageReceived;
			try
			{
				client.DisposeAsync()
					.AsTask()
					.GetAwaiter()
					.GetResult();
			}
			catch (Exception disposalException)
			{
				throw new AggregateException(
					$"PLC 端口 '{PortName}' 客户端初始化失败，"
					+ "且无法释放已创建客户端。",
					initializationException,
					disposalException);
			}
			throw;
		}
	}

	private async Task<Exception?> DisconnectClientAsync()
	{
		try
		{
			await _client
				.DisconnectAsync(CancellationToken.None)
				.ConfigureAwait(continueOnCapturedContext: false);
			return null;
		}
		catch (Exception exception)
		{
			SafeLogError("关闭 PLC 客户端异常。", exception);
			return exception;
		}
	}

	private async Task<Exception?> DisposeClientAsync()
	{
		try
		{
			await _client
				.DisposeAsync()
				.ConfigureAwait(continueOnCapturedContext: false);
			return null;
		}
		catch (Exception exception2)
		{
			SafeLogError("释放 PLC 客户端异常。", exception2);
			return exception2;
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

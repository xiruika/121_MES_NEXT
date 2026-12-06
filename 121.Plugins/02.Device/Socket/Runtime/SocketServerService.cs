using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Socket;

public class SocketServerService : IAsyncDisposable
{
	private const int MessageLevelInfo = 1;

	private const int MessageLevelAlarm = 2;

	private const int StartAttemptCount = 10;

	private static readonly TimeSpan StartRetryDelay = TimeSpan.FromMilliseconds(50L);

	private readonly ILogService _logService;

	private readonly SemaphoreSlim _lifecycleGate = new SemaphoreSlim(1, 1);

	private LegacySocketServerAdapter? _adapter;

	private SocketClientMonitor? _clientMonitor;

	private int _isRunning;

	private int _disposeRequested;

	public bool IsRunning => Volatile.Read(in _isRunning) != 0;

	public event EventHandler<SocketClientConnectionChangedEventArgs>? ClientConnectionChanged;

	public event EventHandler<SocketDataReceivedEventArgs>? DataReceived;

	public event EventHandler<SocketServerMessageEventArgs>? MessageReceived;

	public SocketServerService(ILogService logService)
	{
		_logService = logService ?? throw new ArgumentNullException("logService");
	}

	public async Task<bool> StartAsync(SocketServerOptions options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(options, "options");
		await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		LegacySocketServerAdapter? adapter = null;
		SocketClientMonitor? monitor = null;
		try
		{
			ThrowIfDisposed();
			options.Validate();
			if (IsRunning)
			{
				return true;
			}
			adapter = new LegacySocketServerAdapter(_logService);
			adapter.DataReceived += OnAdapterDataReceived;
			adapter.MessageReceived += OnAdapterMessageReceived;
			if (!adapter.ValidateReflectionDependencies())
			{
				await StopStartComponentsAsync(monitor, adapter).ConfigureAwait(continueOnCapturedContext: false);
				return false;
			}
			if (!adapter.EnableBinaryFormatterCompatibility(options))
			{
				await StopStartComponentsAsync(monitor, adapter).ConfigureAwait(continueOnCapturedContext: false);
				return false;
			}
			await StartAdapterWithRetryAsync(adapter, options, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			cancellationToken.ThrowIfCancellationRequested();
			monitor = new SocketClientMonitor(adapter, _logService);
			monitor.ClientConnectionChanged += OnMonitorClientConnectionChanged;
			Volatile.Write(ref _isRunning, 1);
			try
			{
				monitor.Start(options.MaxClientNum, options.ClientStatePollInterval);
			}
			catch
			{
				Volatile.Write(ref _isRunning, 0);
				throw;
			}
			_adapter = adapter;
			_clientMonitor = monitor;
			SafeLogInfo($"Socket 服务端已启动：{options.ListenIp}:{options.Port}，最大客户端数 {options.MaxClientNum}。");
			return true;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			await StopStartComponentsAsync(monitor, adapter).ConfigureAwait(continueOnCapturedContext: false);
			throw;
		}
		catch (Exception exception)
		{
			await StopStartComponentsAsync(monitor, adapter).ConfigureAwait(continueOnCapturedContext: false);
			SafeLogError("Socket 服务端启动失败。", exception);
			return false;
		}
		finally
		{
			_lifecycleGate.Release();
		}
	}

	public async Task StopAsync(CancellationToken cancellationToken)
	{
		await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			LegacySocketServerAdapter? adapter = _adapter;
			SocketClientMonitor? monitor = _clientMonitor;
			if (adapter == null && monitor == null)
			{
				Volatile.Write(ref _isRunning, 0);
				return;
			}
			Volatile.Write(ref _isRunning, 0);
			_adapter = null;
			_clientMonitor = null;
			IReadOnlyList<SocketClientConnectionChangedEventArgs> disconnectedEvents = Array.Empty<SocketClientConnectionChangedEventArgs>();
			if (monitor != null)
			{
				try
				{
					disconnectedEvents = await monitor.StopAsync().ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception ex)
				{
					Exception exception = ex;
					SafeLogError("Socket 客户端状态监控停止异常。", exception);
				}
				finally
				{
					monitor.ClientConnectionChanged -= OnMonitorClientConnectionChanged;
				}
			}
			if (adapter != null)
			{
				try
				{
					await adapter.StopAsync().ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception ex)
				{
					Exception exception2 = ex;
					SafeLogError("Socket 服务端关闭异常。", exception2);
				}
				finally
				{
					adapter.DataReceived -= OnAdapterDataReceived;
					adapter.MessageReceived -= OnAdapterMessageReceived;
				}
			}
			PublishDisconnectedEvents(disconnectedEvents);
			SafeLogInfo("Socket 服务端已停止。");
		}
		finally
		{
			_lifecycleGate.Release();
		}
	}

	public async Task<bool> SendAsync(object data, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(data, "data");
		await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			ThrowIfDisposed();
			LegacySocketServerAdapter? adapter = _adapter;
			if (!IsRunning || adapter == null)
			{
				SafeLogError("Socket 服务端尚未启动，无法发送数据。");
				return false;
			}
			await adapter.SendAsync(data, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			return true;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Exception exception = ex2;
			SafeLogError("Socket 服务端发送数据异常。", exception);
			return false;
		}
		finally
		{
			_lifecycleGate.Release();
		}
	}

	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposeRequested, 1) != 0)
		{
			return;
		}
		try
		{
			await StopAsync(CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
		}
		finally
		{
			ClientConnectionChanged = null;
			DataReceived = null;
			MessageReceived = null;
			_lifecycleGate.Dispose();
		}
	}

	private async Task StartAdapterWithRetryAsync(LegacySocketServerAdapter adapter, SocketServerOptions options, CancellationToken cancellationToken)
	{
		for (int attempt = 1; attempt <= 10; attempt++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			try
			{
				await adapter.StartOnceAsync(options, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
				break;
			}
			catch (SocketException) when (attempt < 10)
			{
				await Task.Delay(StartRetryDelay, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
	}

	private async Task StopStartComponentsAsync(SocketClientMonitor? monitor, LegacySocketServerAdapter? adapter)
	{
		if (monitor != null)
		{
			try
			{
				await monitor.StopAsync().ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Exception exception = ex;
				SafeLogError("Socket 客户端状态监控停止异常。", exception);
			}
			finally
			{
				monitor.ClientConnectionChanged -= OnMonitorClientConnectionChanged;
			}
		}
		if (adapter == null)
		{
			return;
		}
		try
		{
			await adapter.StopAsync().ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex)
		{
			Exception exception2 = ex;
			SafeLogError("Socket 服务端关闭异常。", exception2);
		}
		finally
		{
			adapter.DataReceived -= OnAdapterDataReceived;
			adapter.MessageReceived -= OnAdapterMessageReceived;
		}
	}

	private void OnAdapterDataReceived(object? sender, SocketDataReceivedEventArgs eventArgs)
	{
		InvokeSafely(DataReceived, eventArgs, "Socket 数据接收回调处理异常。");
	}

	private void OnAdapterMessageReceived(object? sender, SocketServerMessageEventArgs eventArgs)
	{
		LogLegacyMessage(eventArgs);
		InvokeSafely(MessageReceived, eventArgs, "Socket 服务端消息通知处理异常。");
	}

	private void OnMonitorClientConnectionChanged(object? sender, SocketClientConnectionChangedEventArgs eventArgs)
	{
		InvokeSafely(ClientConnectionChanged, eventArgs, "Socket 客户端连接状态通知处理异常。");
	}

	private void LogLegacyMessage(SocketServerMessageEventArgs message)
	{
		string text = message.Description ?? string.Empty;
		string text2 = (string.IsNullOrWhiteSpace(message.Source) ? "Socket服务器" : message.Source);
		try
		{
			switch (message.Level)
			{
			case 1:
				_logService.Info(text, text2);
				break;
			case 2:
				_logService.Alarm(text, text2);
				break;
			default:
				_logService.Error(text, text2);
				break;
			}
		}
		catch
		{
		}
	}

	private void PublishDisconnectedEvents(IEnumerable<SocketClientConnectionChangedEventArgs> events)
	{
		foreach (SocketClientConnectionChangedEventArgs @event in events)
		{
			InvokeSafely(ClientConnectionChanged, @event, "Socket 客户端断开通知处理异常。");
		}
	}

	private void InvokeSafely<TEventArgs>(EventHandler<TEventArgs>? eventHandler, TEventArgs eventArgs, string errorMessage) where TEventArgs : EventArgs
	{
		Delegate[]? array = eventHandler?.GetInvocationList();
		if (array == null)
		{
			return;
		}
		Delegate[] array2 = array;
		foreach (Delegate obj in array2)
		{
			try
			{
				((EventHandler<TEventArgs>)obj)(this, eventArgs);
			}
			catch (Exception exception)
			{
				SafeLogError(errorMessage, exception);
			}
		}
	}

	private void SafeLogInfo(string message)
	{
		try
		{
			_logService.Info(message, "SocketServerService");
		}
		catch
		{
		}
	}

	private void SafeLogError(string message)
	{
		try
		{
			_logService.Error(message, "SocketServerService");
		}
		catch
		{
		}
	}

	private void SafeLogError(string message, Exception exception)
	{
		try
		{
			_logService.Error(message, exception, "SocketServerService");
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

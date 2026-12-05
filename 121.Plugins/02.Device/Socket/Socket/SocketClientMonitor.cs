using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Socket;

internal sealed class SocketClientMonitor
{
	private readonly LegacySocketServerAdapter _adapter;

	private readonly ILogService _logService;

	private CancellationTokenSource? _monitorCancellation;

	private Task? _monitorTask;

	private bool[] _clientStates = Array.Empty<bool>();

	private string?[] _clientAddresses = Array.Empty<string>();

	internal Task? MonitorTask => _monitorTask;

	public event EventHandler<SocketClientConnectionChangedEventArgs>? ClientConnectionChanged;

	public SocketClientMonitor(LegacySocketServerAdapter adapter, ILogService logService)
	{
		_adapter = adapter ?? throw new ArgumentNullException("adapter");
		_logService = logService ?? throw new ArgumentNullException("logService");
	}

	public void Start(int initialClientCapacity, TimeSpan pollInterval)
	{
		if (_monitorCancellation != null)
		{
			throw new InvalidOperationException("Socket 客户端状态监控已经启动。");
		}
		if (initialClientCapacity <= 0)
		{
			throw new ArgumentOutOfRangeException("initialClientCapacity");
		}
		if (pollInterval <= TimeSpan.Zero)
		{
			throw new ArgumentOutOfRangeException("pollInterval");
		}
		_clientStates = new bool[initialClientCapacity];
		_clientAddresses = new string[initialClientCapacity];
		_monitorCancellation = new CancellationTokenSource();
		_monitorTask = MonitorClientsAsync(pollInterval, _monitorCancellation.Token);
	}

	public async Task<IReadOnlyList<SocketClientConnectionChangedEventArgs>> StopAsync()
	{
		CancellationTokenSource? monitorCancellation = _monitorCancellation;
		Task? monitorTask = _monitorTask;
		_monitorCancellation = null;
		_monitorTask = null;
		if (monitorCancellation != null)
		{
			try
			{
				await monitorCancellation.CancelAsync().ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Exception exception = ex;
				SafeLogError("取消 Socket 客户端状态监控异常。", exception);
			}
		}
		if (monitorTask != null)
		{
			try
			{
				await monitorTask.ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException) when (monitorCancellation?.IsCancellationRequested ?? false)
			{
			}
			catch (Exception ex)
			{
				Exception exception2 = ex;
				SafeLogError("Socket 客户端状态监控停止异常。", exception2);
			}
		}
		IReadOnlyList<SocketClientConnectionChangedEventArgs> disconnectedEvents = CreateDisconnectedEvents();
		_clientStates = Array.Empty<bool>();
		_clientAddresses = Array.Empty<string>();
		monitorCancellation?.Dispose();
		return disconnectedEvents;
	}

	private async Task MonitorClientsAsync(TimeSpan pollInterval, CancellationToken cancellationToken)
	{
		try
		{
			while (!cancellationToken.IsCancellationRequested)
			{
				PollClientStates();
				await Task.Delay(pollInterval, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
		}
		catch (Exception ex2)
		{
			Exception exception = ex2;
			SafeLogError("Socket 客户端连接状态监控异常，已停止监控。", exception);
		}
	}

	private void PollClientStates()
	{
		if (!_adapter.TryGetClientStates(out LegacySocketServerAdapter.ClientState[] states))
		{
			throw new InvalidOperationException("Socket 客户端槽位快照不可用。");
		}
		EnsureClientStateCapacity(states.Length);
		DateTimeOffset now = DateTimeOffset.Now;
		LegacySocketServerAdapter.ClientState[] array = states;
		for (int i = 0; i < array.Length; i++)
		{
			LegacySocketServerAdapter.ClientState clientState = array[i];
			int slot = clientState.Slot;
			if ((uint)slot < (uint)_clientStates.Length)
			{
				bool isConnected = clientState.IsConnected;
				string? text = _clientAddresses[slot];
				if (isConnected)
				{
					text = clientState.RemoteEndPoint ?? "无法获取地址";
				}
				if (text == null)
				{
					text = "无法获取地址";
				}
				bool flag = _clientStates[slot];
				if (flag != isConnected)
				{
					_clientStates[slot] = isConnected;
					_clientAddresses[slot] = text;
					ClientConnectionChanged?.Invoke(this, new SocketClientConnectionChangedEventArgs(slot, text, isConnected, now));
				}
			}
		}
	}

	private void EnsureClientStateCapacity(int capacity)
	{
		if (_clientStates.Length < capacity)
		{
			Array.Resize(ref _clientStates, capacity);
			Array.Resize(ref _clientAddresses, capacity);
		}
	}

	private IReadOnlyList<SocketClientConnectionChangedEventArgs> CreateDisconnectedEvents()
	{
		List<SocketClientConnectionChangedEventArgs> list = new List<SocketClientConnectionChangedEventArgs>();
		DateTimeOffset now = DateTimeOffset.Now;
		for (int i = 0; i < _clientStates.Length; i++)
		{
			if (_clientStates[i])
			{
				list.Add(new SocketClientConnectionChangedEventArgs(i, _clientAddresses[i] ?? "无法获取地址", isConnected: false, now));
			}
		}
		return list;
	}

	private void SafeLogError(string message, Exception exception)
	{
		try
		{
			_logService.Error(message, exception, "SocketClientMonitor");
		}
		catch
		{
		}
	}
}

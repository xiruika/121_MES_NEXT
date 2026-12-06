using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Plc;

public sealed class PlcPortManager : IAsyncDisposable
{
	private readonly IPlcClientFactory _clientFactory;

	private readonly ILogService _logService;

	private readonly TimeProvider _timeProvider;

	private readonly SemaphoreSlim _lifecycleGate = new SemaphoreSlim(1, 1);

	private readonly object _portsSyncRoot = new object();

	private readonly Dictionary<string, PlcPort> _ports = new Dictionary<string, PlcPort>(StringComparer.Ordinal);

	private CancellationTokenSource? _runCancellation;

	private Task[] _runTasks = Array.Empty<Task>();

	private int _disposeRequested;

	public event EventHandler<PlcConnectionStateChangedEventArgs>? PortConnectionStateChanged;

	public event EventHandler<PlcClientMessageEventArgs>? PortClientMessageReceived;

	public PlcPortManager(IPlcClientFactory clientFactory, ILogService logService, TimeProvider? timeProvider = null)
	{
		_clientFactory = clientFactory ?? throw new ArgumentNullException("clientFactory");
		_logService = logService ?? throw new ArgumentNullException("logService");
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	public int ActivePollingTaskCount
	{
		get
		{
			lock (_portsSyncRoot)
			{
				return _runCancellation is null
					? 0
					: _runTasks.Length;
			}
		}
	}

	public PlcPort RegisterPort(
		PlcPortOptions options,
		Func<IPlcClient, IEnumerable<IPlcCommunicationUnit>>?
			communicationUnitFactory = null)
	{
		ArgumentNullException.ThrowIfNull(options, "options");
		options.Validate();
		ThrowIfDisposed();
		lock (_portsSyncRoot)
		{
			if (_runCancellation != null)
			{
				throw new InvalidOperationException("PLC 端口管理服务运行期间不能注册新端口。");
			}
			if (_ports.ContainsKey(options.Name))
			{
				throw new ArgumentException("PLC 端口 '" + options.Name + "' 已被注册。", "options");
			}

			PlcPort? plcPort = null;
			try
			{
				plcPort = new PlcPort(
					options,
					_clientFactory,
					_logService,
					_timeProvider);
				if (communicationUnitFactory != null)
				{
					var communicationUnits =
						communicationUnitFactory(plcPort.Client)
						?? throw new ArgumentException(
							"通讯单元工厂不能返回 null。",
							nameof(communicationUnitFactory));
					plcPort.ReplaceCommunicationUnits(
						communicationUnits);
				}
				plcPort.ConnectionStateChanged +=
					OnPortConnectionStateChanged;
				plcPort.ClientMessageReceived +=
					OnPortClientMessageReceived;
				_ports.Add(options.Name, plcPort);
				return plcPort;
			}
			catch (Exception registrationException)
			{
				if (plcPort is null)
				{
					throw;
				}

				plcPort.ConnectionStateChanged -=
					OnPortConnectionStateChanged;
				plcPort.ClientMessageReceived -=
					OnPortClientMessageReceived;
				try
				{
					plcPort.DisposeAsync()
						.AsTask()
						.GetAwaiter()
						.GetResult();
				}
				catch (Exception cleanupException)
				{
					throw new AggregateException(
						$"PLC 端口 '{options.Name}' 注册失败，"
						+ "且无法释放已创建资源。",
						registrationException,
						cleanupException);
				}
				throw;
			}
		}
	}

	public async Task StartAsync(CancellationToken cancellationToken)
	{
		ThrowIfDisposed();
		await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			cancellationToken.ThrowIfCancellationRequested();
			PlcPort[] ports;
			CancellationTokenSource? runCancellation;
			lock (_portsSyncRoot)
			{
				if (_runCancellation != null)
				{
					return;
				}
				ports = _ports.Values.ToArray();
				runCancellation = (_runCancellation = new CancellationTokenSource());
				_runTasks = Array.Empty<Task>();
			}
			Task[] runTasks = Array.Empty<Task>();
			try
			{
				bool[] connectionResults = await Task.WhenAll(ports.Select((PlcPort port) => port.ConnectAsync(cancellationToken))).ConfigureAwait(continueOnCapturedContext: false);
				cancellationToken.ThrowIfCancellationRequested();
				string[] failedPortNames = (from port in ports.Where((PlcPort _, int index) => !connectionResults[index])
					select port.Name).ToArray();
				if (failedPortNames.Length != 0)
				{
					SafeLogInfo(
						"PLC 端口首次连接未全部成功，"
						+ "将继续启动各端口独立轮询并自动重连。"
						+ "未连接端口："
						+ string.Join(", ", failedPortNames)
						+ "。");
				}
				CancellationToken token = runCancellation.Token;
				runTasks = ports.Select((PlcPort port) => RunPortAsync(port, token)).ToArray();
				lock (_portsSyncRoot)
				{
					if (_runCancellation != runCancellation)
					{
						throw new InvalidOperationException("PLC 端口管理器运行状态已被意外修改。");
					}
					_runTasks = runTasks;
				}
				SafeLogInfo($"PLC 连接底座已启动，端口数：{ports.Length}。");
			}
			catch (Exception startException)
			{
				try
				{
					await RollbackStartAsync(
							runCancellation,
							runTasks,
							ports)
						.ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception rollbackException)
				{
					throw new AggregateException(
						"PLC 端口启动失败，且启动回滚未完成。",
						startException,
						rollbackException);
				}

				throw;
			}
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
			CancellationTokenSource? runCancellation;
			Task[] runTasks;
			PlcPort[] ports;
			lock (_portsSyncRoot)
			{
				runCancellation = _runCancellation;
				runTasks = _runTasks;
				ports = _ports.Values.ToArray();
			}
			if (runCancellation == null)
			{
				return;
			}

			List<Exception> failures = new List<Exception>();
			try
			{
				await runCancellation.CancelAsync().ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception exception)
			{
				failures.Add(exception);
				SafeLogError("取消 PLC 轮询任务异常。", exception);
			}

			try
			{
				await Task.WhenAll(runTasks).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception exception)
			{
				failures.Add(exception);
				SafeLogError("等待 PLC 轮询任务结束异常。", exception);
			}

			try
			{
				await DisconnectPortsAsync(ports).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception exception)
			{
				failures.Add(exception);
			}

			lock (_portsSyncRoot)
			{
				if (_runCancellation == runCancellation)
				{
					_runCancellation = null;
					_runTasks = Array.Empty<Task>();
				}
			}

			try
			{
				runCancellation.Dispose();
			}
			catch (Exception exception)
			{
				failures.Add(exception);
			}

			if (failures.Count > 0)
			{
				throw new AggregateException(
					"PLC 连接底座停止未完成。",
					failures);
			}

			SafeLogInfo("PLC 连接底座已停止。");
		}
		finally
		{
			_lifecycleGate.Release();
		}
	}

	public Task<bool> ConnectAsync(string portName, CancellationToken cancellationToken)
	{
		return GetPort(portName).ConnectAsync(cancellationToken);
	}

	public Task DisconnectAsync(string portName, CancellationToken cancellationToken)
	{
		return GetPort(portName).DisconnectAsync(cancellationToken);
	}

	public Task<bool> ReconnectAsync(string portName, CancellationToken cancellationToken)
	{
		return GetPort(portName).ReconnectAsync(cancellationToken);
	}

	public Task PollOnceAsync(string portName, CancellationToken cancellationToken)
	{
		return GetPort(portName).ProcessCycleAsync(cancellationToken);
	}

	public PlcPort GetPort(string portName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(portName, "portName");
		ThrowIfDisposed();
		lock (_portsSyncRoot)
		{
			if (_ports.TryGetValue(portName, out PlcPort? value))
			{
				return value;
			}
		}
		throw new KeyNotFoundException("未找到 PLC 端口 '" + portName + "'。");
	}

	public IReadOnlyDictionary<string, PlcConnectionState> GetStates()
	{
		lock (_portsSyncRoot)
		{
			return _ports.ToDictionary((KeyValuePair<string, PlcPort> pair) => pair.Key, (KeyValuePair<string, PlcPort> pair) => pair.Value.State, StringComparer.Ordinal);
		}
	}

	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposeRequested, 1) != 0)
		{
			return;
		}
		List<Exception> failures = new List<Exception>();
		try
		{
			await StopAsync(CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex)
		{
			Exception exception = ex;
			failures.Add(exception);
		}
		PlcPort[] ports;
		lock (_portsSyncRoot)
		{
			ports = _ports.Values.ToArray();
			_ports.Clear();
		}
		PlcPort[] array = ports;
		foreach (PlcPort port in array)
		{
			port.ConnectionStateChanged -= OnPortConnectionStateChanged;
			port.ClientMessageReceived -= OnPortClientMessageReceived;
			try
			{
				await port.DisposeAsync().ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception item)
			{
				failures.Add(item);
			}
		}
		_lifecycleGate.Dispose();
		if (failures.Count <= 0)
		{
			return;
		}
		throw new AggregateException("PLC 端口管理器释放未完成。", failures);
	}

	private async Task RollbackStartAsync(CancellationTokenSource runCancellation, Task[] runTasks, IReadOnlyList<PlcPort> ports)
	{
		List<Exception> failures = new List<Exception>();
		try
		{
			await runCancellation.CancelAsync().ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex)
		{
			Exception exception = ex;
			failures.Add(exception);
			SafeLogError("取消 PLC 启动过程异常。", exception);
		}
		if (runTasks.Length != 0)
		{
			try
			{
				await Task.WhenAll(runTasks).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Exception exception2 = ex;
				failures.Add(exception2);
				SafeLogError("等待 PLC 启动回滚任务异常。", exception2);
			}
		}

		try
		{
			await DisconnectPortsAsync(ports)
				.ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception exception)
		{
			failures.Add(exception);
		}

		lock (_portsSyncRoot)
		{
			if (_runCancellation == runCancellation)
			{
				_runCancellation = null;
				_runTasks = Array.Empty<Task>();
			}
		}

		try
		{
			runCancellation.Dispose();
		}
		catch (Exception exception)
		{
			failures.Add(exception);
		}

		if (failures.Count > 0)
		{
			throw new AggregateException(
				"PLC 启动回滚未完成。",
				failures);
		}
	}

	private async Task RunPortAsync(PlcPort port, CancellationToken cancellationToken)
	{
		await Task.Yield();
		while (!cancellationToken.IsCancellationRequested)
		{
			long startedTimestamp = Stopwatch.GetTimestamp();
			try
			{
				await port.ProcessCycleAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				break;
			}
			catch (Exception exception)
			{
				SafeLogError("PLC 端口 '" + port.Name + "' 轮询异常。", exception);
			}
			TimeSpan elapsed = Stopwatch.GetElapsedTime(startedTimestamp);
			TimeSpan remainingDelay = port.PollInterval - elapsed;
			if (!(remainingDelay <= TimeSpan.Zero))
			{
				try
				{
					await Task.Delay(remainingDelay, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
				{
					break;
				}
			}
		}
	}

	private async Task DisconnectPortsAsync(IEnumerable<PlcPort> ports)
	{
		List<Exception> failures = new List<Exception>();
		foreach (PlcPort port in ports)
		{
			try
			{
				await port.DisconnectAsync(CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception exception)
			{
				failures.Add(exception);
				SafeLogError("PLC 端口 '" + port.Name + "' 断开异常。", exception);
			}
		}

		if (failures.Count > 0)
		{
			throw new AggregateException(
				"一个或多个 PLC 端口断开失败。",
				failures);
		}
	}

	private void OnPortConnectionStateChanged(object? sender, PlcConnectionStateChangedEventArgs eventArgs)
	{
		InvokeSafely(PortConnectionStateChanged, eventArgs, "PLC 端口连接状态通知异常。");
	}

	private void OnPortClientMessageReceived(object? sender, PlcClientMessageEventArgs eventArgs)
	{
		InvokeSafely(PortClientMessageReceived, eventArgs, "PLC 端口客户端消息通知异常。");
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
			_logService.Info(message, "PlcPortManager");
		}
		catch
		{
		}
	}

	private void SafeLogError(string message, Exception exception)
	{
		try
		{
			_logService.Error(message, exception, "PlcPortManager");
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

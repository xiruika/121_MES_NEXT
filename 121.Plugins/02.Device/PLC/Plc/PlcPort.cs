using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Plc;

public sealed class PlcPort : IAsyncDisposable
{
	public const int MaxTrackedResultCount = 128;

	private sealed record PlcWriteRequest(IPlcCommunicationUnit CommunicationUnit, string WriteResult, string[]? Data);

	private readonly PlcPortOptions _options;

	private readonly PlcConnectionService _connectionService;

	private readonly ILogService _logService;

	private readonly SemaphoreSlim _portGate = new SemaphoreSlim(1, 1);

	private readonly object _unitsSyncRoot = new object();

	private readonly object _resultsSyncRoot = new object();

	private readonly ConcurrentQueue<PlcWriteRequest> _writeQueue = new ConcurrentQueue<PlcWriteRequest>();

	private readonly Queue<PlcPortOperationFailure> _recentFailures = new Queue<PlcPortOperationFailure>();

	private readonly Queue<PlcPortWriteResult> _recentWriteResults = new Queue<PlcPortWriteResult>();

	private readonly Dictionary<
		(string UnitKey, ComUnitOperation Operation),
		string> _failureLogReasons = new Dictionary<
			(string UnitKey, ComUnitOperation Operation),
			string>();

	private IPlcCommunicationUnit[] _communicationUnits = Array.Empty<IPlcCommunicationUnit>();

	private long _executeFailureCount;

	private long _executeSuccessCount;

	private long _writeFailureCount;

	private long _writeSuccessCount;

	private int _disposeRequested;

	public string Name => _options.Name;

	public PlcPortKind Kind => _options.Kind;

	public TimeSpan PollInterval => _options.PollInterval;

	internal IPlcClient Client => _connectionService.Client;

	public IReadOnlyList<IPlcCommunicationUnit> CommunicationUnits
	{
		get
		{
			lock (_unitsSyncRoot)
			{
				return Array.AsReadOnly(_communicationUnits);
			}
		}
	}

	public PlcConnectionState State => _connectionService.State;

	public event EventHandler<PlcConnectionStateChangedEventArgs>? ConnectionStateChanged;

	public event EventHandler<PlcClientMessageEventArgs>? ClientMessageReceived;

	/// <summary>
	/// 当执行或写入返回 false，或因异常失败时发生。
	/// </summary>
	public event Action<PlcPortOperationFailure>? OperationFailed;

	/// <summary>
	/// 每当一个已出队写请求完成时发生。
	/// </summary>
	public event Action<PlcPortWriteResult>? WriteCompleted;

	public long ExecuteSuccessCount => Volatile.Read(in _executeSuccessCount);

	public long ExecuteFailureCount => Volatile.Read(in _executeFailureCount);

	public long WriteSuccessCount => Volatile.Read(in _writeSuccessCount);

	public long WriteFailureCount => Volatile.Read(in _writeFailureCount);

	/// <summary>
	/// 获取最近失败操作快照；仅保留最近
	/// <see cref="MaxTrackedResultCount"/> 条，端口释放时清空。
	/// </summary>
	public IReadOnlyList<PlcPortOperationFailure> RecentFailures
	{
		get
		{
			lock (_resultsSyncRoot)
			{
				return _recentFailures.ToArray();
			}
		}
	}

	/// <summary>
	/// 获取最近写请求结果快照；仅保留最近
	/// <see cref="MaxTrackedResultCount"/> 条，端口释放时清空。
	/// </summary>
	public IReadOnlyList<PlcPortWriteResult> RecentWriteResults
	{
		get
		{
			lock (_resultsSyncRoot)
			{
				return _recentWriteResults.ToArray();
			}
		}
	}

	internal PlcPort(PlcPortOptions options, IPlcClientFactory clientFactory, ILogService logService, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(options, "options");
		ArgumentNullException.ThrowIfNull(clientFactory, "clientFactory");
		ArgumentNullException.ThrowIfNull(logService, "logService");
		options.Validate();
		_options = options;
		_logService = logService;
		_connectionService = new PlcConnectionService(options.Name, options.Connection, clientFactory, logService, timeProvider);
		_connectionService.ConnectionStateChanged += OnConnectionStateChanged;
		_connectionService.ClientMessageReceived += OnClientMessageReceived;
	}

	public void ReplaceCommunicationUnits(IEnumerable<IPlcCommunicationUnit> communicationUnits)
	{
		ArgumentNullException.ThrowIfNull(communicationUnits, "communicationUnits");
		IPlcCommunicationUnit[] array = communicationUnits.ToArray();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		IPlcCommunicationUnit[] array2 = array;
		foreach (IPlcCommunicationUnit plcCommunicationUnit in array2)
		{
			if (plcCommunicationUnit == null)
			{
				throw new ArgumentException("通讯单元集合不能包含 null。", "communicationUnits");
			}
			ArgumentException.ThrowIfNullOrWhiteSpace(plcCommunicationUnit.Key, "unit.Key");
			if (!hashSet.Add(plcCommunicationUnit.Key))
			{
				throw new ArgumentException("通讯单元键 '" + plcCommunicationUnit.Key + "' 已被添加。", "communicationUnits");
			}
		}
		lock (_unitsSyncRoot)
		{
			_communicationUnits = array;
		}
	}

	public void QueueWrite(
		IPlcCommunicationUnit communicationUnit,
		string result,
		string[]? data)
	{
		ArgumentNullException.ThrowIfNull(communicationUnit, "communicationUnit");
		ArgumentNullException.ThrowIfNull(result, "result");
		_writeQueue.Enqueue(
			new PlcWriteRequest(
				communicationUnit,
				result,
				data is null
					? null
					: (string[])data.Clone()));
	}

	public async Task<bool> ConnectAsync(CancellationToken cancellationToken)
	{
		await _portGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			ThrowIfDisposed();
			return await _connectionService.ConnectAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		}
		finally
		{
			_portGate.Release();
		}
	}

	public async Task DisconnectAsync(CancellationToken cancellationToken)
	{
		await _portGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			if (State != PlcConnectionState.Disposed)
			{
				await _connectionService.DisconnectAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		finally
		{
			_portGate.Release();
		}
	}

	public async Task<bool> ReconnectAsync(CancellationToken cancellationToken)
	{
		await _portGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			ThrowIfDisposed();
			return await _connectionService.ReconnectAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		}
		finally
		{
			_portGate.Release();
		}
	}

	public async Task ProcessCycleAsync(CancellationToken cancellationToken)
	{
		await _portGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			ThrowIfDisposed();
			if (!(await _connectionService.EnsureConnectedAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false)))
			{
				return;
			}
			IPlcCommunicationUnit[] units;
			lock (_unitsSyncRoot)
			{
				units = _communicationUnits;
			}
			IPlcCommunicationUnit[] array = units;
			foreach (IPlcCommunicationUnit unit in array)
			{
				cancellationToken.ThrowIfCancellationRequested();
				if (unit.IsEnabled)
				{
					try
					{
						var succeeded = await unit
							.ExecuteAsync(cancellationToken)
							.ConfigureAwait(continueOnCapturedContext: false);
						RecordExecuteResult(unit, succeeded);
					}
					catch (OperationCanceledException)
						when (cancellationToken.IsCancellationRequested)
					{
						throw;
					}
					catch (Exception exception)
					{
						RecordExecuteResult(
							unit,
							succeeded: false,
							exception);
						throw;
					}
				}
			}
			PlcWriteRequest? writeRequest;
			while (_writeQueue.TryDequeue(out writeRequest))
			{
				cancellationToken.ThrowIfCancellationRequested();
				try
				{
					var succeeded = await writeRequest
						.CommunicationUnit
						.WriteAsync(
							writeRequest.WriteResult,
							writeRequest.Data,
							cancellationToken)
						.ConfigureAwait(continueOnCapturedContext: false);
					RecordWriteResult(
						writeRequest,
						succeeded);
				}
				catch (OperationCanceledException)
					when (cancellationToken.IsCancellationRequested)
				{
					throw;
				}
				catch (Exception exception)
				{
					RecordWriteResult(
						writeRequest,
						succeeded: false,
						exception);
					throw;
				}
			}
		}
		finally
		{
			_portGate.Release();
		}
	}

	private void RecordExecuteResult(
		IPlcCommunicationUnit unit,
		bool succeeded,
		Exception? exception = null)
	{
		if (succeeded)
		{
			Interlocked.Increment(ref _executeSuccessCount);
			ClearFailureLogLatch(
				unit.Key,
				ComUnitOperation.Execute);
			return;
		}

		Interlocked.Increment(ref _executeFailureCount);
		AddFailure(
			CreateFailure(
				unit,
				ComUnitOperation.Execute,
				writeResult: null,
				data: null,
				exception));
	}

	private void RecordWriteResult(
		PlcWriteRequest request,
		bool succeeded,
		Exception? exception = null)
	{
		if (succeeded)
		{
			Interlocked.Increment(ref _writeSuccessCount);
			ClearFailureLogLatch(
				request.CommunicationUnit.Key,
				ComUnitOperation.Write);
			AddWriteResult(
				new PlcPortWriteResult(
					Name,
					request.CommunicationUnit.Key,
					succeeded: true,
					request.WriteResult,
					request.Data,
					DateTimeOffset.UtcNow,
					failureReason: null,
					exception: null));
			return;
		}

		Interlocked.Increment(ref _writeFailureCount);
		var failure = CreateFailure(
			request.CommunicationUnit,
			ComUnitOperation.Write,
			request.WriteResult,
			request.Data,
			exception);
		AddFailure(failure);
		AddWriteResult(
			new PlcPortWriteResult(
				Name,
				request.CommunicationUnit.Key,
				succeeded: false,
				request.WriteResult,
				request.Data,
				failure.OccurredAt,
				failure.Reason,
				failure.Exception));
	}

	private PlcPortOperationFailure CreateFailure(
		IPlcCommunicationUnit unit,
		ComUnitOperation operation,
		string? writeResult,
		string[]? data,
		Exception? operationException)
	{
		var lastError = unit.IsEnabled
			&& unit.State != ComUnitRuntimeState.Stopped
			&& unit.LastError?.Operation == operation
				? unit.LastError
				: null;
		var occurredAt = operationException is not null
			? DateTimeOffset.UtcNow
			: lastError?.OccurredAt ?? DateTimeOffset.UtcNow;
		var exception = operationException ?? lastError?.Exception;
		var reason = exception?.Message;
		if (string.IsNullOrWhiteSpace(reason))
		{
			reason = !unit.IsEnabled
				? "通讯单元已禁用，操作未执行。"
				: unit.State == ComUnitRuntimeState.Stopped
					? "通讯单元已停止，操作未执行。"
					: $"通讯单元 '{unit.Key}' 的 "
						+ $"{operation} 操作返回 false。";
		}

		return new PlcPortOperationFailure(
			Name,
			unit.Key,
			operation,
			occurredAt,
			reason,
			exception,
			writeResult,
			data);
	}

	private void AddFailure(PlcPortOperationFailure failure)
	{
		var shouldLog = false;
		lock (_resultsSyncRoot)
		{
			EnqueueBounded(_recentFailures, failure);
			var logKey = (
				failure.UnitKey,
				failure.Operation);
			if (!_failureLogReasons.TryGetValue(
					logKey,
					out var previousReason)
				|| !string.Equals(
					previousReason,
					failure.Reason,
					StringComparison.Ordinal))
			{
				_failureLogReasons[logKey] = failure.Reason;
				shouldLog = true;
			}
		}

		try
		{
			OperationFailed?.Invoke(failure);
		}
		catch (Exception exception)
		{
			SafeLogError(
				"处理 PLC 端口失败通知时发生异常。",
				exception);
		}

		if (shouldLog)
		{
			LogFailure(failure);
		}
	}

	private void AddWriteResult(PlcPortWriteResult writeResult)
	{
		lock (_resultsSyncRoot)
		{
			EnqueueBounded(
				_recentWriteResults,
				writeResult);
		}

		try
		{
			WriteCompleted?.Invoke(writeResult);
		}
		catch (Exception exception)
		{
			SafeLogError(
				"处理 PLC 写入结果通知时发生异常。",
				exception);
		}
	}

	private void ClearFailureLogLatch(
		string unitKey,
		ComUnitOperation operation)
	{
		lock (_resultsSyncRoot)
		{
			_failureLogReasons.Remove((unitKey, operation));
		}
	}

	private void LogFailure(PlcPortOperationFailure failure)
	{
		var message =
			"PLC 通讯单元操作失败。"
			+ $"端口：{failure.PortName}；"
			+ $"通讯单元：{failure.UnitKey}；"
			+ $"操作：{failure.Operation}；"
			+ $"时间：{failure.OccurredAt:O}；"
			+ $"原因：{failure.Reason}";
		if (failure.Operation == ComUnitOperation.Write)
		{
			message += "；"
				+ $"写入结果：{failure.WriteResult ?? "<null>"}；"
				+ $"数据：{FormatData(failure.Data)}";
		}

		SafeLogError(message, failure.Exception);
	}

	private void SafeLogError(
		string message,
		Exception? exception)
	{
		try
		{
			if (exception is null)
			{
				_logService.Error(message, Name);
			}
			else
			{
				_logService.Error(
					message,
					exception,
					Name);
			}
		}
		catch
		{
		}
	}

	private void ClearTrackedResults()
	{
		lock (_resultsSyncRoot)
		{
			_recentFailures.Clear();
			_recentWriteResults.Clear();
			_failureLogReasons.Clear();
		}
	}

	private static void EnqueueBounded<T>(
		Queue<T> queue,
		T item)
	{
		queue.Enqueue(item);
		while (queue.Count > MaxTrackedResultCount)
		{
			queue.Dequeue();
		}
	}

	private static string FormatData(
		IReadOnlyList<string>? data)
	{
		return data is null
			? "<null>"
			: data.Count == 0
				? "<empty>"
				: string.Join(",", data);
	}

	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposeRequested, 1) != 0)
		{
			return;
		}
		await _portGate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		List<Exception> failures = new List<Exception>();
		try
		{
			PlcWriteRequest? result;
			while (_writeQueue.TryDequeue(out result))
			{
			}
			IPlcCommunicationUnit[] units;
			lock (_unitsSyncRoot)
			{
				units = _communicationUnits;
			}
			IPlcCommunicationUnit[] array = units;
			foreach (IPlcCommunicationUnit unit in array)
			{
				try
				{
					await unit.StopAsync(CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception item)
				{
					failures.Add(item);
				}
			}

			_connectionService.ConnectionStateChanged -= OnConnectionStateChanged;
			_connectionService.ClientMessageReceived -= OnClientMessageReceived;
			try
			{
				await _connectionService.DisposeAsync().ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Exception exception = ex;
				failures.Add(exception);
			}

			if (failures.Count > 0)
			{
				throw new AggregateException("PLC 端口 '" + Name + "' 释放未完成。", failures);
			}
		}
		finally
		{
			ClearTrackedResults();
			_portGate.Release();
			_portGate.Dispose();
		}
	}

	private void OnConnectionStateChanged(object? sender, PlcConnectionStateChangedEventArgs eventArgs)
	{
		ConnectionStateChanged?.Invoke(this, eventArgs);
	}

	private void OnClientMessageReceived(object? sender, PlcClientMessageEventArgs eventArgs)
	{
		ClientMessageReceived?.Invoke(this, eventArgs);
	}

	private void ThrowIfDisposed()
	{
		ObjectDisposedException.ThrowIf(Volatile.Read(in _disposeRequested) != 0, this);
	}
}

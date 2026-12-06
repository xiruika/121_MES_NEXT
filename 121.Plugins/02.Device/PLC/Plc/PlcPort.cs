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
	private sealed record PlcWriteRequest(IPlcCommunicationUnit CommunicationUnit, string WriteResult, string[]? Data);

	private readonly PlcPortOptions _options;

	private readonly PlcConnectionService _connectionService;

	private readonly SemaphoreSlim _portGate = new SemaphoreSlim(1, 1);

	private readonly object _unitsSyncRoot = new object();

	private readonly ConcurrentQueue<PlcWriteRequest> _writeQueue = new ConcurrentQueue<PlcWriteRequest>();

	private IPlcCommunicationUnit[] _communicationUnits = Array.Empty<IPlcCommunicationUnit>();

	private int _disposeRequested;

	public string Name => _options.Name;

	public PlcPortKind Kind => _options.Kind;

	public TimeSpan PollInterval => _options.PollInterval;

	internal IPlcClient Client => _connectionService.Client;

	public PlcConnectionState State => _connectionService.State;

	public event EventHandler<PlcConnectionStateChangedEventArgs>? ConnectionStateChanged;

	public event EventHandler<PlcClientMessageEventArgs>? ClientMessageReceived;

	internal PlcPort(PlcPortOptions options, IPlcClientFactory clientFactory, ILogService logService, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(options, "options");
		ArgumentNullException.ThrowIfNull(clientFactory, "clientFactory");
		ArgumentNullException.ThrowIfNull(logService, "logService");
		options.Validate();
		_options = options;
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
		_writeQueue.Enqueue(new PlcWriteRequest(communicationUnit, result, data));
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
					await unit.ExecuteAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			PlcWriteRequest? writeRequest;
			while (_writeQueue.TryDequeue(out writeRequest))
			{
				cancellationToken.ThrowIfCancellationRequested();
				await writeRequest.CommunicationUnit.WriteAsync(writeRequest.WriteResult, writeRequest.Data, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		finally
		{
			_portGate.Release();
		}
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
			if (failures.Count > 0)
			{
				throw new AggregateException("PLC 端口 '" + Name + "' 释放未完成。", failures);
			}
		}
		finally
		{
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

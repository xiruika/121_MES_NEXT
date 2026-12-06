using System;
using System.Threading;
using System.Threading.Tasks;
using Mes121.Contracts.Logging;
using PLC;

namespace Mes121.DevicePlugin.Plc;

public sealed class LegacyPlcClient : IPlcClient, IAsyncDisposable
{
	private const int MessageLevelInfo = 1;

	private const int MessageLevelAlarm = 2;

	private readonly string _portName;

	private readonly PlcConnectionSettings _settings;

	private readonly ILogService _logService;

	private readonly TimeProvider _timeProvider;

	private readonly SemaphoreSlim _operationGate = new SemaphoreSlim(1, 1);

	private BaseCom? _client;

	private int _disposeRequested;

	public event EventHandler<PlcClientMessageEventArgs>? MessageReceived;

	public LegacyPlcClient(string portName, PlcConnectionSettings settings, ILogService logService, TimeProvider? timeProvider = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(portName, "portName");
		ArgumentNullException.ThrowIfNull(settings, "settings");
		ArgumentNullException.ThrowIfNull(logService, "logService");
		settings.Validate();
		_portName = portName;
		_settings = settings;
		_logService = logService;
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	public Task<bool> ConnectAsync(CancellationToken cancellationToken)
	{
		return ExecuteExclusiveAsync(ConnectCore, cancellationToken);
	}

	public Task<bool> ReconnectAsync(CancellationToken cancellationToken)
	{
		return ExecuteExclusiveAsync(ReconnectCore, cancellationToken);
	}

	public Task<bool> GetConnectedStateAsync(CancellationToken cancellationToken)
	{
		return ExecuteExclusiveAsync(() => _client?.Connected ?? false, cancellationToken);
	}

	public Task<PlcReadResult> ReadAsync(
		AddrInfo address,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(address, "address");
		return ExecuteExclusiveAsync(() => ReadCore(address), cancellationToken);
	}

	public Task<bool> WriteAsync(
		AddrInfo address,
		string value,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(address, "address");
		ArgumentNullException.ThrowIfNull(value, "value");
		return ExecuteExclusiveAsync(
			() => WriteCore(address, value),
			cancellationToken);
	}

	public async Task DisconnectAsync(CancellationToken cancellationToken)
	{
		await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			await Task.Run((Action)DisconnectCore, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
		}
		finally
		{
			_operationGate.Release();
		}
	}

	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposeRequested, 1) != 0)
		{
			return;
		}
		// Wait for the exclusive gate so a started synchronous PLC.dll call
		// finishes before the same client is disconnected or disposed.
		await _operationGate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			await Task.Run((Action)DisconnectCore, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
		}
		finally
		{
			_operationGate.Release();
			_operationGate.Dispose();
		}
	}

	private async Task<T> ExecuteExclusiveAsync<T>(
		Func<T> operation,
		CancellationToken cancellationToken)
	{
		await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			ThrowIfDisposeRequested();
			// Cancellation affects queueing and the caller-visible task. A
			// synchronous PLC.dll call that has already started cannot be
			// forcibly interrupted and must finish before releasing the gate.
			var result = await Task.Run(operation, cancellationToken)
				.ConfigureAwait(continueOnCapturedContext: false);
			cancellationToken.ThrowIfCancellationRequested();
			return result;
		}
		finally
		{
			_operationGate.Release();
		}
	}

	private bool ConnectCore()
	{
		ThrowIfDisposeRequested();
		if (_client == null)
		{
			_client = CreateClient();
			_client.MessageCallBackEvent += OnLegacyMessage;
		}
		else if (!_client.Connected)
		{
			_client.Close();
		}
		return _client.Connected || _client.Connect();
	}

	private bool ReconnectCore()
	{
		ThrowIfDisposeRequested();
		return _client?.Reconnect() ?? false;
	}

	private PlcReadResult ReadCore(AddrInfo address)
	{
		ThrowIfDisposeRequested();
		object[]? values = null;
		var client = _client;
		var succeeded = client is not null
			&& client.Read(ref values, address);
		return new PlcReadResult(succeeded, values);
	}

	private bool WriteCore(AddrInfo address, string value)
	{
		ThrowIfDisposeRequested();
		return _client?.Write(address, value) ?? false;
	}

	private void DisconnectCore()
	{
		BaseCom? baseCom = Interlocked.Exchange(ref _client, null);
		if (baseCom != null)
		{
			baseCom.MessageCallBackEvent -= OnLegacyMessage;
			baseCom.Close();
		}
	}

	private BaseCom CreateClient()
	{
		EthernetStruct ethernetStruct = new EthernetStruct();
		ethernetStruct.Init();
		ethernetStruct.PlcType = (EPLCType)_settings.PlcType;
		ethernetStruct.RemoteIP = _settings.RemoteIp;
		ethernetStruct.RemotePort = _settings.RemotePort;
		ethernetStruct.LocalIP = _settings.LocalIp;
		ethernetStruct.LocalPort = _settings.LocalPort;
		ethernetStruct.IsBindLocal = _settings.IsBindLocal;
		ethernetStruct.PingNum = _settings.PingNum;
		ethernetStruct.PingTimeOut = _settings.PingTimeout;
		return BaseCom.CreateInstance(_portName, ethernetStruct) ?? throw new InvalidOperationException("PLC 驱动未为端口 '" + _portName + "' 创建客户端。");
	}

	private void OnLegacyMessage(object sender, MessageCallBackEventArgs eventArgs)
	{
		PlcClientMessageEventArgs e = new PlcClientMessageEventArgs(eventArgs.type, eventArgs.level, eventArgs.describe, eventArgs.source, _timeProvider.GetUtcNow());
		try
		{
			MessageReceived?.Invoke(this, e);
		}
		catch (Exception exception)
		{
			SafeLogError("PLC 消息通知处理失败。", exception, e.Source);
		}
		LogLegacyMessage(e);
	}

	private void LogLegacyMessage(PlcClientMessageEventArgs message)
	{
		string text = message.Source ?? _portName;
		string text2 = message.Description ?? string.Empty;
		try
		{
			switch (message.Level)
			{
			case 1:
				_logService.Info(text2, text);
				break;
			case 2:
				_logService.Alarm(text2, text);
				break;
			default:
				_logService.Error(text2, text);
				break;
			}
		}
		catch
		{
		}
	}

	private void SafeLogError(string message, Exception exception, string? source)
	{
		try
		{
			_logService.Error(message, exception, string.IsNullOrWhiteSpace(source) ? _portName : source);
		}
		catch
		{
		}
	}

	private void ThrowIfDisposeRequested()
	{
		ObjectDisposedException.ThrowIf(Volatile.Read(in _disposeRequested) != 0, this);
	}
}

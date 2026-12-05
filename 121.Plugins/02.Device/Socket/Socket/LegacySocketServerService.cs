using System;
using System.Threading;
using System.Threading.Tasks;
using MYSocket;
using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Socket;

public sealed class LegacySocketServerService : SocketServerService
{
	private readonly ILogService _logService;

	public new event EventHandler<LegacySocketDataReceivedEventArgs>? DataReceived;

	public LegacySocketServerService(ILogService logService)
		: base(logService)
	{
		_logService = logService ?? throw new ArgumentNullException("logService");
		base.DataReceived += OnCoreDataReceived;
	}

	public async Task<bool> SendAsync(SocketTransferDataKit data, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(data, "data");
		return await SendAsync((object)data, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
	}

	public new async ValueTask DisposeAsync()
	{
		base.DataReceived -= OnCoreDataReceived;
		try
		{
			await base.DisposeAsync().ConfigureAwait(continueOnCapturedContext: false);
		}
		finally
		{
			DataReceived = null;
		}
	}

	private void OnCoreDataReceived(object? sender, SocketDataReceivedEventArgs eventArgs)
	{
		if (!(eventArgs.Data is SocketTransferDataKit data))
		{
			SafeLogError("Socket 数据对象不是旧 MYSocket.SocketTransferDataKit。");
			return;
		}
		LegacySocketDataReceivedEventArgs e = new LegacySocketDataReceivedEventArgs(data, eventArgs.Timestamp);
		Delegate[]? array = DataReceived?.GetInvocationList();
		if (array == null)
		{
			return;
		}
		Delegate[] array2 = array;
		foreach (Delegate obj in array2)
		{
			try
			{
				((EventHandler<LegacySocketDataReceivedEventArgs>)obj)(this, e);
			}
			catch (Exception exception)
			{
				SafeLogError("Socket 数据接收回调处理异常。", exception);
			}
		}
	}

	private void SafeLogError(string message)
	{
		try
		{
			_logService.Error(message, "LegacySocketServerService");
		}
		catch
		{
		}
	}

	private void SafeLogError(string message, Exception exception)
	{
		try
		{
			_logService.Error(message, exception, "LegacySocketServerService");
		}
		catch
		{
		}
	}
}

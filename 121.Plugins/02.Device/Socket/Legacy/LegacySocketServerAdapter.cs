using System;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MYSocket;
using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Socket;

internal sealed class LegacySocketServerAdapter
{
	internal readonly record struct ClientState(int Slot, bool IsConnected, string? RemoteEndPoint);

	private static readonly FieldInfo? ClientArrayField = typeof(SocketServer).GetField("ClientArr", BindingFlags.Instance | BindingFlags.NonPublic);

	private static readonly FieldInfo? ServerSocketField = typeof(SocketServer).GetField("Server", BindingFlags.Instance | BindingFlags.NonPublic);

	private readonly ILogService _logService;

	private SocketServer? _server;

	private bool _binaryFormatterLeaseHeld;

	public event EventHandler<SocketDataReceivedEventArgs>? DataReceived;

	public event EventHandler<SocketServerMessageEventArgs>? MessageReceived;

	public LegacySocketServerAdapter(ILogService logService)
	{
		_logService = logService ?? throw new ArgumentNullException("logService");
	}

	public bool ValidateReflectionDependencies()
	{
		if (ClientArrayField is null)
		{
			SafeLogError("旧 MYSocket.SocketServer.ClientArr 私有字段不存在，拒绝启动 Socket 服务端。");
			return false;
		}
		if (!ClientArrayField.FieldType.IsArray)
		{
			SafeLogError("旧 MYSocket.SocketServer.ClientArr 字段类型不是数组，实际类型为 " + ClientArrayField.FieldType.FullName + "，拒绝启动 Socket 服务端。");
			return false;
		}
		Type? elementType = ClientArrayField.FieldType.GetElementType();
		if (elementType is null || !typeof(SocketClient).IsAssignableFrom(elementType))
		{
			SafeLogError("旧 MYSocket.SocketServer.ClientArr 数组元素类型无效，实际类型为 " + (elementType?.FullName ?? "未知") + "，拒绝启动 Socket 服务端。");
			return false;
		}
		if (ServerSocketField is null)
		{
			SafeLogError("旧 MYSocket.SocketServer.Server 私有字段不存在，拒绝启动 Socket 服务端。");
			return false;
		}
		if (!typeof(System.Net.Sockets.Socket).IsAssignableFrom(ServerSocketField.FieldType))
		{
			SafeLogError("旧 MYSocket.SocketServer.Server 字段类型不是 Socket，实际类型为 " + ServerSocketField.FieldType.FullName + "，拒绝启动 Socket 服务端。");
			return false;
		}
		return true;
	}

	public bool EnableBinaryFormatterCompatibility(SocketServerOptions options)
	{
		ArgumentNullException.ThrowIfNull(options, "options");
		if (!options.EnableUnsafeBinaryFormatterSerialization)
		{
			SafeLogError("旧 MYSocket 协议使用 BinaryFormatter。当前配置禁止启用兼容开关，服务端拒绝启动。");
			return false;
		}
		if (_binaryFormatterLeaseHeld)
		{
			return true;
		}
		bool flag = LegacyBinaryFormatterCompatibility.Acquire();
		_binaryFormatterLeaseHeld = true;
		if (flag)
		{
			SafeLogAlarm("已显式启用旧 Socket BinaryFormatter 线格式。该协议不包含长度帧，且反序列化不受信任网络数据存在安全风险；仅允许可信设备客户端接入。");
		}
		return true;
	}

	public async Task StartOnceAsync(SocketServerOptions options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(options, "options");
		cancellationToken.ThrowIfCancellationRequested();
		if (_server != null)
		{
			throw new InvalidOperationException("旧 Socket 服务端实例已经创建。");
		}
		SocketServer server = new SocketServer(options.ListenIp, options.Port, options.MaxClientNum);
		server.eventReceiveData += OnLegacyDataReceived;
		server.SocketMsgCallBackEvent += OnLegacyMessage;
		_server = server;
		try
		{
			await Task.Run((Action)server.StartServer, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			ValidateServerInstanceReflection(server);
		}
		catch
		{
			await CleanupServerAsync(server).ConfigureAwait(continueOnCapturedContext: false);
			throw;
		}
	}

	public Task SendAsync(object data, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(data, "data");
		SocketTransferDataKit? legacyData = data as SocketTransferDataKit;
		if (legacyData == null)
		{
			throw new ArgumentException("发送数据必须是旧 MYSocket.SocketTransferDataKit。", "data");
		}
		SocketServer server = _server ?? throw new InvalidOperationException("旧 Socket 服务端实例尚未创建。");
		return Task.Run(() =>
		{
			server.Send(legacyData);
		}, cancellationToken);
	}

	public bool TryGetClientStates(out ClientState[] states)
	{
		SocketServer? server = _server;
		if (server == null || !(ClientArrayField?.GetValue(server) is Array array))
		{
			states = Array.Empty<ClientState>();
			return false;
		}
		states = new ClientState[array.Length];
		for (int i = 0; i < array.Length; i++)
		{
			SocketClient? socketClient = array.GetValue(i) as SocketClient;
			bool flag = socketClient?.isUse ?? false;
			string? remoteEndPoint = flag && socketClient != null
				? TryGetRemoteEndPoint(socketClient)
				: null;
			states[i] = new ClientState(i, flag, remoteEndPoint);
		}
		return true;
	}

	public async Task StopAsync()
	{
		SocketServer? server = Interlocked.Exchange(ref _server, null);
		if (server != null)
		{
			try
			{
				await Task.Run((Action)server.Close, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Exception exception = ex;
				SafeLogError("Socket 服务端关闭异常。", exception);
			}
			finally
			{
				ForceCloseLegacyResources(server);
				DetachServerEvents(server);
			}
		}
		ReleaseBinaryFormatterCompatibility();
	}

	private async Task CleanupServerAsync(SocketServer server)
	{
		try
		{
			await Task.Run((Action)server.Close, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex)
		{
			Exception exception = ex;
			SafeLogError("清理 Socket 服务端失败。", exception);
		}
		finally
		{
			ForceCloseLegacyResources(server);
			DetachServerEvents(server);
			if (_server == server)
			{
				_server = null;
			}
		}
	}

	private void ValidateServerInstanceReflection(SocketServer server)
	{
		if (!(ClientArrayField?.GetValue(server) is Array))
		{
			throw new InvalidOperationException("旧 MYSocket.SocketServer.ClientArr 运行实例不可用，Socket 服务端启动已回滚。");
		}
		if (!(ServerSocketField?.GetValue(server) is System.Net.Sockets.Socket))
		{
			throw new InvalidOperationException("旧 MYSocket.SocketServer.Server 运行实例不可用，Socket 服务端启动已回滚。");
		}
	}

	private void ForceCloseLegacyResources(SocketServer server)
	{
		if (ClientArrayField?.GetValue(server) is Array array)
		{
			for (int i = 0; i < array.Length; i++)
			{
				if (array.GetValue(i) is SocketClient socketClient)
				{
					try
					{
						socketClient.Close();
					}
					catch
					{
					}
					System.Net.Sockets.Socket? socket = socketClient.socket;
					socketClient.socket = null;
					socketClient.isUse = false;
					try
					{
						socket?.Dispose();
					}
					catch
					{
					}
				}
			}
		}
		if (!(ServerSocketField?.GetValue(server) is System.Net.Sockets.Socket socket2))
		{
			return;
		}
		ServerSocketField.SetValue(server, null);
		try
		{
			socket2.Close();
		}
		catch
		{
		}
		try
		{
			socket2.Dispose();
		}
		catch
		{
		}
	}

	private void OnLegacyDataReceived(SocketTransferDataKit data)
	{
		DataReceived?.Invoke(this, new SocketDataReceivedEventArgs(data, DateTimeOffset.Now));
	}

	private void OnLegacyMessage(SocketMsgCallBackEventArgs eventArgs)
	{
		MessageReceived?.Invoke(this, new SocketServerMessageEventArgs(eventArgs.type, eventArgs.level, eventArgs.describe, eventArgs.source, eventArgs.time));
	}

	private void DetachServerEvents(SocketServer server)
	{
		server.eventReceiveData -= OnLegacyDataReceived;
		server.SocketMsgCallBackEvent -= OnLegacyMessage;
	}

	private static string? TryGetRemoteEndPoint(SocketClient client)
	{
		try
		{
			return client.GetAdress();
		}
		catch
		{
			return null;
		}
	}

	private void ReleaseBinaryFormatterCompatibility()
	{
		if (!_binaryFormatterLeaseHeld)
		{
			return;
		}
		_binaryFormatterLeaseHeld = false;
		try
		{
			if (LegacyBinaryFormatterCompatibility.Release())
			{
				SafeLogInfo("旧 Socket 服务已停止，已关闭由 DevicePlugin 启用的 BinaryFormatter 兼容开关。");
			}
		}
		catch (Exception exception)
		{
			SafeLogError("恢复 Socket BinaryFormatter 兼容开关异常。", exception);
		}
	}

	private void SafeLogInfo(string message)
	{
		try
		{
			_logService.Info(message, "LegacySocketServerAdapter");
		}
		catch
		{
		}
	}

	private void SafeLogAlarm(string message)
	{
		try
		{
			_logService.Alarm(message, "LegacySocketServerAdapter");
		}
		catch
		{
		}
	}

	private void SafeLogError(string message)
	{
		try
		{
			_logService.Error(message, "LegacySocketServerAdapter");
		}
		catch
		{
		}
	}

	private void SafeLogError(string message, Exception exception)
	{
		try
		{
			_logService.Error(message, exception, "LegacySocketServerAdapter");
		}
		catch
		{
		}
	}
}

using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.Loader;
using Mes121.App.Services.Plugins;
using Mes121.Contracts;
using Mes121.DevicePlugin.Socket;
using Xunit;
using SocketPluginType = Mes121.DevicePlugin.Socket.SocketPlugin;

namespace Mes121.Tests;

[Collection("LegacySocketCompatibility")]
public sealed class LegacySocketServerTests
{
    [Fact]
    public void ServerNetConfigurationReader_ReadsLegacyIpAndPort()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "TestData",
            "LegacyConfigS0",
            "ServerNet.xml");

        var options = LegacyServerNetConfigurationReader.Read(path);

        Assert.Equal("192.168.3.161", options.ListenIp);
        Assert.Equal(8080, options.Port);
        Assert.Equal(10, options.MaxClientNum);
        Assert.False(options.EnableUnsafeBinaryFormatterSerialization);
    }

    [Fact]
    public async Task Server_NotifiesConnectionReceivesSendsAndNotifiesDisconnect()
    {
        var port = GetAvailablePort();
        var log = new RecordingLogService();
        await using var service = new SocketServerService(log);

        var connected = new TaskCompletionSource<
            SocketClientConnectionChangedEventArgs>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var disconnected = new TaskCompletionSource<
            SocketClientConnectionChangedEventArgs>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var received = new TaskCompletionSource<object>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        service.ClientConnectionChanged += (_, eventArgs) =>
        {
            if (eventArgs.IsConnected)
            {
                connected.TrySetResult(eventArgs);
            }
            else
            {
                disconnected.TrySetResult(eventArgs);
            }
        };
        service.DataReceived += (_, eventArgs) =>
        {
            if (GetTransferDeviceId(eventArgs.Data) == 42)
            {
                received.TrySetResult(eventArgs.Data);
            }
        };

        Assert.True(await service.StartAsync(
            CreateOptions(port),
            CancellationToken.None));
        Assert.True(service.IsRunning);
        Assert.True(LegacyBinaryFormatterCompatibility.IsEnabled);

        using var client = new TcpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await client.ConnectAsync(
            IPAddress.Loopback,
            port,
            timeout.Token);
        var stream = client.GetStream();

        var connectionEvent = await connected.Task.WaitAsync(timeout.Token);
        Assert.StartsWith(
            "127.0.0.1:",
            connectionEvent.RemoteEndPoint);

        var inbound = CreateTransferData(42);
        var inboundBytes = SerializeTransferData(inbound);
        await stream.WriteAsync(inboundBytes, timeout.Token);

        var receivedData = await received.Task.WaitAsync(timeout.Token);
        Assert.Equal(42, GetTransferDeviceId(receivedData));

        var outbound = CreateTransferData(77);
        var expectedBytes = SerializeTransferData(outbound);
        var readTask = ReadExactlyAsync(
            stream,
            expectedBytes.Length,
            timeout.Token);

        Assert.True(await service.SendAsync(outbound, timeout.Token));
        var actualBytes = await readTask;
        var sentData = DeserializeTransferData(actualBytes);
        Assert.Equal(77, GetTransferDeviceId(sentData));

        client.Close();
        await disconnected.Task.WaitAsync(timeout.Token);
    }

    [Fact]
    public async Task DataReceivedSubscriberException_DoesNotStopServer()
    {
        var port = GetAvailablePort();
        var log = new RecordingLogService();
        await using var service = new SocketServerService(log);
        var secondPacket = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var packetCount = 0;

        service.DataReceived += (_, _) =>
        {
            if (Interlocked.Increment(ref packetCount) == 2)
            {
                secondPacket.TrySetResult();
            }

            throw new InvalidOperationException("模拟接收回调异常");
        };

        Assert.True(await service.StartAsync(
            CreateOptions(port),
            CancellationToken.None));

        using var client = new TcpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await client.ConnectAsync(
            IPAddress.Loopback,
            port,
            timeout.Token);
        var stream = client.GetStream();

        var payload = SerializeTransferData(CreateTransferData(1));
        await stream.WriteAsync(payload, timeout.Token);
        await Task.Delay(150, timeout.Token);
        await stream.WriteAsync(payload, timeout.Token);
        await secondPacket.Task.WaitAsync(timeout.Token);

        Assert.True(service.IsRunning);
        Assert.Contains(
            log.ErrorMessages,
            message => message.Contains(
                "Socket 数据接收回调处理异常",
                StringComparison.Ordinal));
    }

    [Fact]
    public async Task StartAsync_ReturnsFalseWhenPortIsOccupied()
    {
        var switchWasEnabled =
            LegacyBinaryFormatterCompatibility.IsEnabled;
        var occupiedListener = new TcpListener(
            IPAddress.Loopback,
            port: 0);
        occupiedListener.Start();

        try
        {
            var port = ((IPEndPoint)occupiedListener.LocalEndpoint).Port;
            var log = new RecordingLogService();
            await using var service = new LegacySocketServerService(log);

            Assert.False(await service.StartAsync(
                CreateOptions(port),
                CancellationToken.None));
            Assert.False(service.IsRunning);
            Assert.Contains(
                log.ErrorMessages,
                message => message.Contains(
                    "Socket 服务端启动失败",
                    StringComparison.Ordinal));
            Assert.Equal(
                switchWasEnabled,
                LegacyBinaryFormatterCompatibility.IsEnabled);
        }
        finally
        {
            occupiedListener.Stop();
        }
    }

    [Fact]
    public async Task Server_CanStartAndStopTenTimesWithoutBlocking()
    {
        var port = GetAvailablePort();
        var log = new RecordingLogService();
        await using var service = new LegacySocketServerService(log);

        for (var iteration = 0; iteration < 10; iteration++)
        {
            var started = await service.StartAsync(
                CreateOptions(port),
                CancellationToken.None);
            Assert.True(
                started,
                $"Iteration {iteration}: "
                + string.Join(" | ", log.ErrorMessages));
            Assert.True(service.IsRunning);

            await service.StopAsync(CancellationToken.None)
                .WaitAsync(TimeSpan.FromSeconds(2));
            Assert.False(service.IsRunning);
        }
    }

    [Fact]
    public async Task StartCancellationAfterSuccess_DoesNotStopClientMonitoring()
    {
        var port = GetAvailablePort();
        var log = new RecordingLogService();
        await using var service = new LegacySocketServerService(log);
        using var startupCancellation = new CancellationTokenSource();
        var connected = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        service.ClientConnectionChanged += (_, eventArgs) =>
        {
            if (eventArgs.IsConnected)
            {
                connected.TrySetResult();
            }
        };

        Assert.True(await service.StartAsync(
            CreateOptions(port),
            startupCancellation.Token));

        await startupCancellation.CancelAsync();

        using var client = new TcpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await client.ConnectAsync(
            IPAddress.Loopback,
            port,
            timeout.Token);
        await connected.Task.WaitAsync(timeout.Token);

        Assert.True(service.IsRunning);

        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Stop_WaitsForClientMonitoringTaskToComplete()
    {
        var port = GetAvailablePort();
        var log = new RecordingLogService();
        await using var service = new LegacySocketServerService(log);

        Assert.True(await service.StartAsync(
            CreateOptions(port),
            CancellationToken.None));

        var monitorField = typeof(SocketServerService).GetField(
            "_clientMonitor",
            BindingFlags.Instance | BindingFlags.NonPublic);
        var monitor = monitorField?.GetValue(service)
            ?? throw new InvalidOperationException(
                "找不到 Socket 客户端状态监视器。");
        var monitorTaskProperty = monitor.GetType().GetProperty(
            "MonitorTask",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(
                "找不到 Socket 客户端状态监控任务。");
        var monitorTask = Assert.IsAssignableFrom<Task>(
            monitorTaskProperty.GetValue(monitor));
        Assert.False(monitorTask.IsCompleted);

        await service.StopAsync(CancellationToken.None);

        Assert.True(monitorTask.IsCompleted);
        Assert.True(monitorTask.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task StartAndStop_ReleaseBinaryFormatterCompatibilitySwitch()
    {
        var switchWasEnabled = LegacyBinaryFormatterCompatibility.IsEnabled;
        var port = GetAvailablePort();
        var log = new RecordingLogService();
        await using var service = new LegacySocketServerService(log);

        Assert.True(await service.StartAsync(
            CreateOptions(port),
            CancellationToken.None));
        Assert.True(LegacyBinaryFormatterCompatibility.IsEnabled);

        await service.StopAsync(CancellationToken.None);

        Assert.Equal(
            switchWasEnabled,
            LegacyBinaryFormatterCompatibility.IsEnabled);
    }

    [Fact]
    public async Task Stop_WhenSwitchWasHostEnabled_LeavesItEnabled()
    {
        var switchWasEnabled =
            LegacyBinaryFormatterCompatibility.IsEnabled;
        AppContext.SetSwitch(
            LegacyBinaryFormatterCompatibility.SwitchName,
            isEnabled: true);
        var log = new RecordingLogService();
        await using var service = new LegacySocketServerService(log);

        try
        {
            Assert.True(await service.StartAsync(
                CreateOptions(GetAvailablePort()),
                CancellationToken.None));
            Assert.True(
                LegacyBinaryFormatterCompatibility.IsEnabled);

            await service.StopAsync(CancellationToken.None);

            Assert.True(
                LegacyBinaryFormatterCompatibility.IsEnabled);
        }
        finally
        {
            AppContext.SetSwitch(
                LegacyBinaryFormatterCompatibility.SwitchName,
                switchWasEnabled);
        }
    }

    [Fact]
    public async Task Start_CancelledDuringRetry_ReleasesCompatibility()
    {
        var switchWasEnabled =
            LegacyBinaryFormatterCompatibility.IsEnabled;
        var occupiedListener = new TcpListener(
            IPAddress.Loopback,
            port: 0);
        occupiedListener.Start();

        try
        {
            var port =
                ((IPEndPoint)occupiedListener.LocalEndpoint).Port;
            var log = new RecordingLogService();
            await using var service =
                new LegacySocketServerService(log);
            using var startupCancellation =
                new CancellationTokenSource();

            var startTask = service.StartAsync(
                CreateOptions(port),
                startupCancellation.Token);
            await WaitUntilAsync(
                () => LegacyBinaryFormatterCompatibility.IsEnabled
                    || startTask.IsCompleted);
            Assert.True(
                LegacyBinaryFormatterCompatibility.IsEnabled);

            await startupCancellation.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => startTask);
            Assert.False(service.IsRunning);
            Assert.Equal(
                switchWasEnabled,
                LegacyBinaryFormatterCompatibility.IsEnabled);
        }
        finally
        {
            occupiedListener.Stop();
        }
    }

    [Fact]
    public async Task MultipleServers_KeepCompatibilityUntilLastServerStops()
    {
        var switchWasEnabled = LegacyBinaryFormatterCompatibility.IsEnabled;
        var log = new RecordingLogService();
        await using var first = new LegacySocketServerService(log);
        await using var second = new LegacySocketServerService(log);

        Assert.True(await first.StartAsync(
            CreateOptions(GetAvailablePort()),
            CancellationToken.None));
        Assert.True(await second.StartAsync(
            CreateOptions(GetAvailablePort()),
            CancellationToken.None));

        await first.StopAsync(CancellationToken.None);
        Assert.True(LegacyBinaryFormatterCompatibility.IsEnabled);

        await second.StopAsync(CancellationToken.None);
        Assert.Equal(
            switchWasEnabled,
            LegacyBinaryFormatterCompatibility.IsEnabled);
    }

    [Fact]
    public async Task
        Start_WhenCompatibilityDefaultsToDisabled_RejectsWithoutChangingSwitch()
    {
        var switchWasEnabled = LegacyBinaryFormatterCompatibility.IsEnabled;
        var options = CreateOptions(GetAvailablePort());
        var incompatibleOptions = new SocketServerOptions
        {
            ListenIp = options.ListenIp,
            Port = options.Port,
            MaxClientNum = options.MaxClientNum,
            ClientStatePollInterval = options.ClientStatePollInterval
        };
        var log = new RecordingLogService();
        await using var service = new LegacySocketServerService(log);

        Assert.False(await service.StartAsync(
            incompatibleOptions,
            CancellationToken.None));

        Assert.False(service.IsRunning);
        Assert.Equal(
            switchWasEnabled,
            LegacyBinaryFormatterCompatibility.IsEnabled);
        Assert.Contains(
            log.ErrorMessages,
            message => message.Contains(
                "BinaryFormatter",
                StringComparison.Ordinal));
    }

    [Fact]
    public async Task Dispose_ClearsServiceEventHandlers()
    {
        var log = new RecordingLogService();
        var service = new LegacySocketServerService(log);

        service.ClientConnectionChanged += (_, _) => { };
        service.DataReceived += (_, _) => { };
        service.MessageReceived += (_, _) => { };

        await service.DisposeAsync();

        Assert.Null(
            GetEventField(
                    typeof(SocketServerService),
                    nameof(service.ClientConnectionChanged))
                .GetValue(service));
        Assert.Null(
            GetEventField(
                    typeof(LegacySocketServerService),
                    nameof(service.DataReceived))
                .GetValue(service));
        Assert.Null(
            GetEventField(
                    typeof(SocketServerService),
                    nameof(service.MessageReceived))
                .GetValue(service));
    }

    [Fact]
    public async Task SocketPluginLifecycle_StopsSocketServer()
    {
        var switchWasEnabled =
            LegacyBinaryFormatterCompatibility.IsEnabled;
        var port = GetAvailablePort();
        var plugin = new SocketPluginType();

        Assert.True(await plugin.StartSocketServerAsync(
            CreateOptions(port),
            CancellationToken.None));
        Assert.NotNull(plugin.SocketServerService);
        Assert.True(plugin.SocketServerService.IsRunning);

        await plugin.StopAsync();

        Assert.False(plugin.SocketServerService.IsRunning);
        Assert.Equal(
            switchWasEnabled,
            LegacyBinaryFormatterCompatibility.IsEnabled);
    }

    [Fact]
    public async Task DeployedPlugin_CanStartSocketAndSerializeInPluginLoadContext()
    {
        var sourcePackageDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Plugins",
            "SocketPlugin");
        var temporaryRoot = Directory.CreateTempSubdirectory(
            "121MES.SocketPlugin.");
        var isolatedPackageDirectory = Directory.CreateDirectory(
            Path.Combine(temporaryRoot.FullName, "SocketPlugin"));

        foreach (var sourceFile in Directory.EnumerateFiles(
            sourcePackageDirectory))
        {
            File.Copy(
                sourceFile,
                Path.Combine(
                    isolatedPackageDirectory.FullName,
                    Path.GetFileName(sourceFile)));
        }

        var log = new RecordingLogService();
        var manager = new PluginManager(
            log,
            temporaryRoot.FullName,
            new TestPluginContext());
        IPlugin? plugin = null;
        var pluginStarted = false;

        try
        {
            manager.LoadPlugins();
            plugin = manager.GetPluginById("device.socket");
            Assert.NotNull(plugin);

            using var timeout = new CancellationTokenSource(
                TimeSpan.FromSeconds(5));
            Assert.True(await manager.StartPluginAsync(
                plugin.Id,
                timeout.Token));
            pluginStarted = true;

            var pluginType = plugin.GetType();
            var pluginAssembly = pluginType.Assembly;
            var optionsType = pluginAssembly.GetType(
                "Mes121.DevicePlugin.Socket.SocketServerOptions",
                throwOnError: true)!;
            var options = Activator.CreateInstance(optionsType)!;
            optionsType.GetProperty("ListenIp")!.SetValue(
                options,
                "127.0.0.1");
            optionsType.GetProperty("Port")!.SetValue(
                options,
                GetAvailablePort());
            optionsType.GetProperty(
                    "EnableUnsafeBinaryFormatterSerialization")!
                .SetValue(options, true);

            var startMethod = pluginType.GetMethod(
                "StartSocketServerAsync",
                [optionsType, typeof(CancellationToken)])!;
            var startTask = (Task<bool>)startMethod.Invoke(
                plugin,
                [options, timeout.Token])!;
            Assert.True(await startTask.WaitAsync(timeout.Token));

            var socketAssembly = AssemblyLoadContext
                .GetLoadContext(pluginAssembly)!
                .LoadFromAssemblyName(new System.Reflection.AssemblyName(
                    "MYSocket"));
            var transferType = socketAssembly.GetType(
                "MYSocket.SocketTransferDataKit",
                throwOnError: true)!;
            var transferData = Activator.CreateInstance(transferType)!;
            transferType.GetField("DeviceID")!.SetValue(
                transferData,
                99);

            var serviceProperty = pluginType.GetProperty(
                "SocketServerService")!;
            var service = serviceProperty.GetValue(plugin)!;
            Assert.NotNull(service);

            var sendMethod = service.GetType().GetMethod(
                "SendAsync",
                [transferType, typeof(CancellationToken)])!;
            var sendTask = (Task<bool>)sendMethod.Invoke(
                service,
                [transferData, timeout.Token])!;
            Assert.True(await sendTask.WaitAsync(timeout.Token));
        }
        finally
        {
            if (pluginStarted && plugin is not null)
            {
                Assert.True(await manager.StopPluginAsync(plugin.Id));
            }

            try
            {
                temporaryRoot.Delete(recursive: true);
            }
            catch
            {
                // 非收集式插件加载上下文可能暂时保留对临时 DLL 的引用。
            }
        }
    }

    private static SocketServerOptions CreateOptions(int port)
        => new()
        {
            ListenIp = "127.0.0.1",
            Port = port,
            MaxClientNum = 10,
            ClientStatePollInterval = TimeSpan.FromMilliseconds(20),
            EnableUnsafeBinaryFormatterSerialization = true
        };

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var timeoutAt = DateTimeOffset.UtcNow
            + TimeSpan.FromSeconds(2);
        while (!condition())
        {
            if (DateTimeOffset.UtcNow >= timeoutAt)
            {
                throw new TimeoutException(
                    "等待 Socket 兼容开关状态变化超时。");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(10))
                .ConfigureAwait(false);
        }
    }

    private static int GetAvailablePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();

        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }

    private static object CreateTransferData(int deviceId)
    {
        var transferType = GetTransferDataType();
        var data = Activator.CreateInstance(transferType)
            ?? throw new InvalidOperationException(
                "无法创建 MYSocket.SocketTransferDataKit。");
        transferType.GetField("DeviceID")!.SetValue(data, deviceId);
        return data;
    }

    private static int GetTransferDeviceId(object data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var deviceId = data.GetType().GetField("DeviceID")?.GetValue(data)
            ?? throw new InvalidOperationException(
                "Socket 数据不包含 DeviceID。");
        return Convert.ToInt32(deviceId);
    }

    private static byte[] SerializeTransferData(object data)
    {
        var convertMethod = GetDataConvertMethod(
            "ConvertToBinary",
            parameterCount: 1);
        if (convertMethod.ContainsGenericParameters)
        {
            convertMethod = convertMethod.MakeGenericMethod(data.GetType());
        }

        return Assert.IsType<byte[]>(
            convertMethod.Invoke(null, [data]));
    }

    private static object DeserializeTransferData(byte[] data)
    {
        var convertMethod = GetDataConvertMethod(
            "ConvertToClass",
            parameterCount: 2);
        if (convertMethod.ContainsGenericParameters)
        {
            convertMethod =
                convertMethod.MakeGenericMethod(GetTransferDataType());
        }

        return convertMethod.Invoke(
                null,
                [Activator.CreateInstance(GetTransferDataType()), data])
            ?? throw new InvalidOperationException(
                "无法反序列化 MYSocket.SocketTransferDataKit。");
    }

    private static Type GetTransferDataType()
        => Assembly.Load(new AssemblyName("MYSocket"))
            .GetType("MYSocket.SocketTransferDataKit", throwOnError: true)!;

    private static MethodInfo GetDataConvertMethod(
        string methodName,
        int parameterCount)
        => Assembly.Load(new AssemblyName("MYSocket"))
            .GetType("MYSocket.DataConvert", throwOnError: true)!
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(
                method => method.Name == methodName
                    && method.GetParameters().Length == parameterCount);

    private static FieldInfo GetEventField(
        Type serviceType,
        string eventName)
        => serviceType.GetField(
                eventName,
                BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(
                $"找不到事件字段 {eventName}。");

    private static async Task<byte[]> ReadExactlyAsync(
        NetworkStream stream,
        int length,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[length];
        var offset = 0;

        while (offset < buffer.Length)
        {
            var count = await stream.ReadAsync(
                buffer.AsMemory(offset),
                cancellationToken);
            if (count == 0)
            {
                throw new EndOfStreamException(
                    "Socket 客户端在读取完整数据包前已断开。");
            }

            offset += count;
        }

        return buffer;
    }

    private sealed class TestPluginContext : IPluginContext
    {
        public void LogInfo(string message)
        {
        }

        public void LogError(string message, Exception? exception = null)
        {
        }

        public string? GetConfig(string key) => null;

        public void SaveConfig(string key, string value)
        {
        }
    }
}

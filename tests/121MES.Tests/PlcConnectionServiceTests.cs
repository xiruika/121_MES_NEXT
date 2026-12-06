using Mes121.DevicePlugin.Plc;
using Xunit;

namespace Mes121.Tests;

public sealed class PlcConnectionServiceTests
{
    [Fact]
    public void ConnectionSettings_PreserveLegacyDefaultsAndProtocolValues()
    {
        var settings = new PlcConnectionSettings();

        Assert.Equal(PlcProtocol.BeckhoffAds, settings.PlcType);
        Assert.Equal("127.0.0.1", settings.RemoteIp);
        Assert.Equal(705, settings.RemotePort);
        Assert.Equal("127.0.0.1", settings.LocalIp);
        Assert.Equal(0, settings.LocalPort);
        Assert.False(settings.IsBindLocal);
        Assert.Equal(3, settings.PingNum);
        Assert.Equal(3000, settings.PingTimeout);

        Assert.Equal(0, (int)PlcProtocol.MelsecMc);
        Assert.Equal(1, (int)PlcProtocol.OmronFins);
        Assert.Equal(2, (int)PlcProtocol.OmronEip);
        Assert.Equal(3, (int)PlcProtocol.BeckhoffAds);
        Assert.Equal(4, (int)PlcProtocol.ModbusTcp);
        Assert.Equal(5, (int)PlcProtocol.ModbusRtu);
        Assert.Equal(6, (int)PlcProtocol.ModbusAscii);
    }

    [Fact]
    public void Constructor_CreatesExactlyOneClient()
    {
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();

        var service = CreateService(factory, log);

        Assert.Single(factory.CreatedClients);
    }

    [Fact]
    public async Task ConnectAndDisconnect_KeepClientAndNotify()
    {
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        var states = new List<PlcConnectionState>();
        await using var service = CreateService(factory, log);
        service.ConnectionStateChanged += (_, eventArgs) =>
            states.Add(eventArgs.NewState);

        Assert.True(await service.ConnectAsync(CancellationToken.None));

        var client = factory.LastClient;
        Assert.True(client.IsConnected);
        Assert.Equal(1, client.ConnectCount);
        Assert.Equal(PlcConnectionState.Connected, service.State);
        Assert.Equal(
            [
                PlcConnectionState.Connecting,
                PlcConnectionState.Connected
            ],
            states);

        await service.DisconnectAsync(CancellationToken.None);

        Assert.False(client.IsConnected);
        Assert.Equal(1, client.DisconnectCount);
        Assert.Equal(0, client.DisposeCount);
        Assert.Equal(PlcConnectionState.Disconnected, service.State);
        Assert.Single(factory.CreatedClients);

        Assert.True(await service.ConnectAsync(CancellationToken.None));

        Assert.Same(client, factory.LastClient);
        Assert.Single(factory.CreatedClients);
        Assert.Equal(2, client.ConnectCount);
    }

    [Fact]
    public async Task ReconnectAsync_UpdatesStateAndLogsSuccess()
    {
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var service = CreateService(factory, log);

        Assert.True(await service.ConnectAsync(CancellationToken.None));
        var client = factory.LastClient;
        client.IsConnected = false;

        Assert.True(await service.ReconnectAsync(CancellationToken.None));

        Assert.True(client.IsConnected);
        Assert.Equal(1, client.ReconnectCount);
        Assert.Equal(PlcConnectionState.Connected, service.State);
        Assert.Single(factory.CreatedClients);
        Assert.Same(client, factory.LastClient);
        Assert.Contains(
            log.InfoMessages,
            message => message.Contains(
                "SignalPort重连成功！",
                StringComparison.Ordinal));
    }

    [Fact]
    public async Task EnsureConnected_WaitsTwoHundredMillisecondsBeforeReconnect()
    {
        var timeProvider = new ManualTimeProvider();
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var service = CreateService(
            factory,
            log,
            timeProvider);

        Assert.True(await service.ConnectAsync(CancellationToken.None));
        var client = factory.LastClient;
        client.IsConnected = false;

        Assert.False(
            await service.EnsureConnectedAsync(CancellationToken.None));
        Assert.Equal(0, client.ReconnectCount);
        Assert.Contains(
            log.AlarmMessages,
            message => message.Contains(
                "SignalPort断开连接！",
                StringComparison.Ordinal));

        timeProvider.Advance(TimeSpan.FromMilliseconds(199));
        Assert.False(
            await service.EnsureConnectedAsync(CancellationToken.None));
        Assert.Equal(0, client.ReconnectCount);

        timeProvider.Advance(TimeSpan.FromMilliseconds(1));
        Assert.True(
            await service.EnsureConnectedAsync(CancellationToken.None));
        Assert.Equal(1, client.ReconnectCount);
    }

    [Fact]
    public async Task AutomaticReconnect_LogsFailureEveryFiftyAttempts()
    {
        var timeProvider = new ManualTimeProvider();
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        await using var service = CreateService(
            factory,
            log,
            timeProvider);

        Assert.True(await service.ConnectAsync(CancellationToken.None));
        var client = factory.LastClient;
        client.IsConnected = false;
        client.ReconnectHandler = _ => Task.FromResult(false);

        Assert.False(
            await service.EnsureConnectedAsync(CancellationToken.None));

        for (var attempt = 1; attempt <= 50; attempt++)
        {
            timeProvider.Advance(PlcLegacyTiming.ReconnectInterval);
            Assert.False(
                await service.EnsureConnectedAsync(CancellationToken.None));
        }

        Assert.Equal(50, client.ReconnectCount);
        Assert.Single(factory.CreatedClients);
        Assert.Same(client, factory.LastClient);
        Assert.Single(
            log.AlarmMessages,
            message => message.Contains(
                "SignalPort重连失败(50次)！",
                StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConnectAsync_CancellationLeavesServiceUsable()
    {
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        factory.ClientFactory = static () =>
        {
            var client = new FakePlcClient();
            client.ConnectHandler = async cancellationToken =>
            {
                await Task.Delay(
                        Timeout.InfiniteTimeSpan,
                        cancellationToken)
                    .ConfigureAwait(false);
                return true;
            };
            return client;
        };
        await using var service = CreateService(factory, log);

        using var cancellation = new CancellationTokenSource(
            TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.ConnectAsync(cancellation.Token));

        var client = factory.LastClient;
        Assert.Equal(PlcConnectionState.Disconnected, service.State);
        Assert.Single(factory.CreatedClients);
        Assert.Equal(1, client.DisconnectCount);
        Assert.Equal(0, client.DisposeCount);
        Assert.Contains(
            log.InfoMessages,
            message => message.Contains(
                "端口连接已取消",
                StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConnectAsync_ExceptionIsLoggedAndNextAttemptCanSucceed()
    {
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        var client = new FakePlcClient();
        var connectAttempt = 0;
        client.ConnectHandler = _ =>
        {
            if (Interlocked.Increment(ref connectAttempt) == 1)
            {
                throw new InvalidOperationException(
                    "模拟 PLC 连接异常");
            }

            client.IsConnected = true;
            return Task.FromResult(true);
        };
        factory.ClientFactory = () =>
            client;

        await using var service = CreateService(factory, log);

        Assert.False(await service.ConnectAsync(CancellationToken.None));
        Assert.Equal(PlcConnectionState.Faulted, service.State);
        Assert.Contains(
            log.ErrorMessages,
            message => message.Contains(
                "端口连接异常",
                StringComparison.Ordinal));

        Assert.True(await service.ConnectAsync(CancellationToken.None));
        Assert.Equal(PlcConnectionState.Connected, service.State);
        Assert.Same(client, factory.LastClient);
        Assert.Single(factory.CreatedClients);
        Assert.Equal(0, client.DisposeCount);
    }

    [Fact]
    public async Task DisposeAsync_UnsubscribesAndDisposesClientOnlyOnce()
    {
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        var service = CreateService(factory, log);
        var client = factory.LastClient;

        Assert.Equal(1, client.MessageSubscriberCount);

        await service.DisposeAsync();
        await service.DisposeAsync();

        Assert.Equal(0, client.MessageSubscriberCount);
        Assert.Equal(1, client.DisposeCount);
        Assert.Single(factory.CreatedClients);
    }

    [Fact]
    public async Task DisposeAsync_WhenDisconnectAndDisposeFail_AggregatesAndCompletesOnce()
    {
        var factory = new FakePlcClientFactory();
        var log = new RecordingLogService();
        var service = CreateService(factory, log);
        var client = factory.LastClient;
        client.DisconnectHandler = static _ =>
            Task.FromException(
                new InvalidOperationException(
                    "disconnect failed"));
        client.DisposeHandler = static () =>
            ValueTask.FromException(
                new InvalidOperationException(
                    "dispose failed"));

        var exception = await Assert.ThrowsAsync<AggregateException>(
            () => service.DisposeAsync().AsTask());

        Assert.Equal(2, exception.InnerExceptions.Count);
        Assert.Contains(
            exception.InnerExceptions,
            item => item.Message.Contains(
                "disconnect failed",
                StringComparison.Ordinal));
        Assert.Contains(
            exception.InnerExceptions,
            item => item.Message.Contains(
                "dispose failed",
                StringComparison.Ordinal));
        Assert.Equal(0, client.MessageSubscriberCount);
        Assert.Equal(1, client.DisposeCount);
        Assert.Equal(PlcConnectionState.Faulted, service.State);

        await service.DisposeAsync();

        Assert.Equal(1, client.DisposeCount);
        Assert.Equal(1, client.DisconnectCount);
    }

    private static PlcConnectionService CreateService(
        IPlcClientFactory factory,
        RecordingLogService log,
        TimeProvider? timeProvider = null)
        => new(
            "SignalPort",
            new PlcConnectionSettings
            {
                PlcType = PlcProtocol.OmronEip,
                RemoteIp = "192.168.3.100",
                RemotePort = 44818,
                LocalIp = "192.168.3.161",
                LocalPort = 8000,
                IsBindLocal = false,
                PingNum = 3,
                PingTimeout = 3000
            },
            factory,
            log,
            timeProvider);
}

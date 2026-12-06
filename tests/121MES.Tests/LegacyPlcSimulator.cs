using Mes121.DevicePlugin.Plc;
using PLC;

namespace Mes121.Tests;

internal sealed class LegacyPlcSimulator : IPlcClient
{
    private readonly object _syncRoot = new();
    private readonly Dictionary<string, object[]> _values =
        new(StringComparer.Ordinal);
    private readonly HashSet<string> _readFailures =
        new(StringComparer.Ordinal);
    private readonly HashSet<string> _writeFailures =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, Exception> _readExceptions =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, Exception> _writeExceptions =
        new(StringComparer.Ordinal);
    private readonly List<string> _operations = [];

    private bool _isConnected = true;
    private int _connectCount;
    private int _reconnectCount;
    private int _disconnectCount;
    private int _disposeCount;

    public event EventHandler<PlcClientMessageEventArgs>? MessageReceived;

    public bool IsConnected
    {
        get
        {
            lock (_syncRoot)
            {
                return _isConnected;
            }
        }
        set
        {
            lock (_syncRoot)
            {
                _isConnected = value;
            }
        }
    }

    public IReadOnlyList<string> Operations
    {
        get
        {
            lock (_syncRoot)
            {
                return _operations.ToArray();
            }
        }
    }

    public int ConnectCount => Volatile.Read(ref _connectCount);

    public int ReconnectCount => Volatile.Read(ref _reconnectCount);

    public int DisconnectCount => Volatile.Read(ref _disconnectCount);

    public int DisposeCount => Volatile.Read(ref _disposeCount);

    public int MessageSubscriberCount
        => MessageReceived?.GetInvocationList().Length ?? 0;

    public void SetReadValue(AddrInfo address, params object[] values)
    {
        ArgumentNullException.ThrowIfNull(address);
        var addressKey = GetAddressKey(address);
        lock (_syncRoot)
        {
            _values[addressKey] = values.ToArray();
            _readFailures.Remove(addressKey);
        }
    }

    public void FailRead(AddrInfo address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var addressKey = GetAddressKey(address);
        lock (_syncRoot)
        {
            _readFailures.Add(addressKey);
        }
    }

    public void FailWrite(AddrInfo address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var addressKey = GetAddressKey(address);
        lock (_syncRoot)
        {
            _writeFailures.Add(addressKey);
        }
    }

    public void ClearReadFailure(AddrInfo address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var addressKey = GetAddressKey(address);
        lock (_syncRoot)
        {
            _readFailures.Remove(addressKey);
        }
    }

    public void ClearWriteFailure(AddrInfo address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var addressKey = GetAddressKey(address);
        lock (_syncRoot)
        {
            _writeFailures.Remove(addressKey);
        }
    }

    public void ThrowNextRead(
        AddrInfo address,
        Exception exception)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(exception);
        lock (_syncRoot)
        {
            _readExceptions[GetAddressKey(address)] = exception;
        }
    }

    public void ThrowNextWrite(
        AddrInfo address,
        Exception exception)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(exception);
        lock (_syncRoot)
        {
            _writeExceptions[GetAddressKey(address)] = exception;
        }
    }

    public void ClearOperations()
    {
        lock (_syncRoot)
        {
            _operations.Clear();
        }
    }

    public object[] GetValue(AddrInfo address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var addressKey = GetAddressKey(address);
        lock (_syncRoot)
        {
            return _values.TryGetValue(addressKey, out var values)
                ? values.ToArray()
                : [];
        }
    }

    public Task<bool> ConnectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Interlocked.Increment(ref _connectCount);
        IsConnected = true;
        return Task.FromResult(true);
    }

    public Task<bool> ReconnectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Interlocked.Increment(ref _reconnectCount);
        IsConnected = true;
        return Task.FromResult(true);
    }

    public Task<bool> GetConnectedStateAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(IsConnected);
    }

    public Task DisconnectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Interlocked.Increment(ref _disconnectCount);
        IsConnected = false;
        return Task.CompletedTask;
    }

    public Task<PlcReadResult> ReadAsync(
        AddrInfo address,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);
        cancellationToken.ThrowIfCancellationRequested();
        var addressKey = GetAddressKey(address);

        lock (_syncRoot)
        {
            _operations.Add($"read:{address.AddrLabel}");
            if (_readExceptions.Remove(
                    addressKey,
                    out var expectedException))
            {
                throw expectedException;
            }

            if (!_isConnected
                || _readFailures.Contains(addressKey))
            {
                return Task.FromResult(new PlcReadResult(false));
            }

            var values = _values.TryGetValue(
                addressKey,
                out var configuredValues)
                ? configuredValues.ToArray()
                : [];
            return Task.FromResult(new PlcReadResult(true, values));
        }
    }

    public Task<bool> WriteAsync(
        AddrInfo address,
        string value,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(value);
        cancellationToken.ThrowIfCancellationRequested();
        var addressKey = GetAddressKey(address);

        lock (_syncRoot)
        {
            _operations.Add($"write:{address.AddrLabel}={value}");
            if (_writeExceptions.Remove(
                    addressKey,
                    out var expectedException))
            {
                throw expectedException;
            }

            if (!_isConnected
                || _writeFailures.Contains(addressKey))
            {
                return Task.FromResult(false);
            }

            _values[addressKey] = [value];
            return Task.FromResult(true);
        }
    }

    public ValueTask DisposeAsync()
    {
        Interlocked.Increment(ref _disposeCount);
        IsConnected = false;
        return ValueTask.CompletedTask;
    }

    public void RaiseMessage(
        int type,
        int level,
        string description,
        string source)
    {
        MessageReceived?.Invoke(
            this,
            new PlcClientMessageEventArgs(
                type,
                level,
                description,
                source,
                DateTimeOffset.UtcNow));
    }

    private static string GetAddressKey(AddrInfo address)
    {
        if (address is not AddrInfo_OMRON_EIP omronAddress)
        {
            return address.AddrLabel;
        }

        return string.Join(
            "\u001F",
            omronAddress.AddrLabel,
            omronAddress.AddressType,
            omronAddress.LabelIndex,
            omronAddress.LabelLength,
            omronAddress.StorageType,
            omronAddress.DataType);
    }
}

internal static class SimulatedAddress
{
    public static AddrInfo Create(string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        return new AddrInfo
        {
            AddrLabel = label
        };
    }
}

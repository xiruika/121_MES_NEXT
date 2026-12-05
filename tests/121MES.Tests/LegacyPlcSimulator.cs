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
    private readonly List<string> _operations = [];

    private bool _isConnected = true;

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

    public void SetReadValue(AddrInfo address, params object[] values)
    {
        ArgumentNullException.ThrowIfNull(address);
        lock (_syncRoot)
        {
            _values[address.AddrLabel] = values.ToArray();
            _readFailures.Remove(address.AddrLabel);
        }
    }

    public void FailRead(AddrInfo address)
    {
        ArgumentNullException.ThrowIfNull(address);
        lock (_syncRoot)
        {
            _readFailures.Add(address.AddrLabel);
        }
    }

    public void FailWrite(AddrInfo address)
    {
        ArgumentNullException.ThrowIfNull(address);
        lock (_syncRoot)
        {
            _writeFailures.Add(address.AddrLabel);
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
        lock (_syncRoot)
        {
            return _values.TryGetValue(address.AddrLabel, out var values)
                ? values.ToArray()
                : [];
        }
    }

    public Task<bool> ConnectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IsConnected = true;
        return Task.FromResult(true);
    }

    public Task<bool> ReconnectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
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
        IsConnected = false;
        return Task.CompletedTask;
    }

    public Task<PlcReadResult> ReadAsync(
        AddrInfo address,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_syncRoot)
        {
            _operations.Add($"read:{address.AddrLabel}");
            if (!_isConnected
                || _readFailures.Contains(address.AddrLabel))
            {
                return Task.FromResult(new PlcReadResult(false));
            }

            var values = _values.TryGetValue(
                address.AddrLabel,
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

        lock (_syncRoot)
        {
            _operations.Add($"write:{address.AddrLabel}={value}");
            if (!_isConnected
                || _writeFailures.Contains(address.AddrLabel))
            {
                return Task.FromResult(false);
            }

            _values[address.AddrLabel] = [value];
            return Task.FromResult(true);
        }
    }

    public ValueTask DisposeAsync()
    {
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

using Mes121.Contracts;

namespace Mes121.Tests;

internal sealed class RecordingDevicePluginContext(
    Action<string>? onInfo = null,
    IReadOnlyDictionary<string, string>? configurationValues = null)
    : IPluginContext
{
    private readonly object _syncRoot = new();
    private readonly List<string> _infoMessages = [];
    private readonly List<string> _errorMessages = [];

    public IReadOnlyList<string> InfoMessages
    {
        get
        {
            lock (_syncRoot)
            {
                return _infoMessages.ToArray();
            }
        }
    }

    public IReadOnlyList<string> ErrorMessages
    {
        get
        {
            lock (_syncRoot)
            {
                return _errorMessages.ToArray();
            }
        }
    }

    public void LogInfo(string message)
    {
        lock (_syncRoot)
        {
            _infoMessages.Add(message);
        }

        onInfo?.Invoke(message);
    }

    public void LogError(string message, Exception? exception = null)
    {
        lock (_syncRoot)
        {
            _errorMessages.Add(
                exception is null
                    ? message
                    : $"{message} | {exception.Message}");
        }
    }

    public string? GetConfig(string key)
        => configurationValues is not null
            && configurationValues.TryGetValue(key, out var value)
                ? value
                : null;

    public void SaveConfig(string key, string value)
    {
    }
}

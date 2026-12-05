using Mes121.App.Services;
using Mes121.Contracts;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;

namespace Mes121.App.Services.Plugins;

/// <summary>
/// 管理插件运行状态、启动、停止和活动移除。
/// </summary>
internal sealed class PluginLifecycleService
{
    private const string AutoStartConfigKeyPrefix = "Plugins.AutoStart.";

    private readonly PluginRegistry _registry;
    private readonly ILogService _logService;
    private readonly IConfigService? _configService;

    public PluginLifecycleService(
        PluginRegistry registry,
        ILogService logService,
        IConfigService? configService = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
        _configService = configService;
    }

    /// <summary>
    /// 当插件运行状态发生实际变化时发生。
    /// </summary>
    public event EventHandler<PluginStatusChangedEventArgs>? PluginStatusChanged;

    /// <summary>
    /// 按插件默认设置和可选配置启动所有 AutoStart 插件。
    /// </summary>
    public async Task StartAutoStartPluginsAsync(
        CancellationToken cancellationToken = default)
    {
        var registrations = _registry
            .GetAllRegistrations()
            .OrderBy(registration => registration.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        _logService.Info($"开始检查插件自动启动，已注册插件 {registrations.Length} 个。");

        var candidateCount = 0;
        var successCount = 0;
        var failureCount = 0;
        var wasCanceled = false;

        foreach (var registration in registrations)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                wasCanceled = true;
                _logService.Info("插件自动启动已取消，剩余插件不再启动。");
                break;
            }

            bool shouldAutoStart;
            try
            {
                shouldAutoStart = ResolveAutoStart(registration);
            }
            catch (Exception exception)
            {
                failureCount++;
                RecordAutoStartFailure(registration, exception);
                _logService.Error(
                    $"读取插件“{registration.Id}”的 AutoStart 设置失败，"
                    + "已跳过自动启动。",
                    exception);
                continue;
            }

            if (!shouldAutoStart)
            {
                continue;
            }

            candidateCount++;
            _logService.Info(
                $"插件符合自动启动条件：{registration.Name}（{registration.Id}）");

            try
            {
                var started = await StartPluginAsync(
                        registration.Id,
                        cancellationToken)
                    .ConfigureAwait(false);

                if (started)
                {
                    successCount++;
                    continue;
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    wasCanceled = true;
                    _logService.Info("插件自动启动已取消，剩余插件不再启动。");
                    break;
                }

                failureCount++;
                _logService.Error(
                    $"插件自动启动失败：{registration.Name}（{registration.Id}）");
            }
            catch (Exception exception)
            {
                failureCount++;
                RecordAutoStartFailure(registration, exception);
                _logService.Error(
                    $"插件自动启动时发生未处理异常："
                    + $"{registration.Name}（{registration.Id}）",
                    exception);
            }
        }

        var cancellationText = wasCanceled ? "，批次已取消" : string.Empty;
        _logService.Info(
            $"插件自动启动完成：候选 {candidateCount} 个，"
            + $"成功 {successCount} 个，失败 {failureCount} 个{cancellationText}。");
    }

    /// <summary>
    /// 记录自动启动失败。插件处于活动状态（正在启动、运行或停止）时
    /// 只记录日志，不覆盖其状态和错误信息，避免运行中的插件被误标记为失败。
    /// </summary>
    private void RecordAutoStartFailure(
        PluginRegistration registration,
        Exception exception)
    {
        if (registration.Status is PluginStatus.Starting
            or PluginStatus.Running
            or PluginStatus.Stopping)
        {
            _logService.Info(
                $"插件“{registration.Id}”处于活动状态（{registration.Status}），"
                + "自动启动失败只记录日志，不改变插件状态。");
            return;
        }

        registration.SetError(exception);
        UpdatePluginStatus(registration, PluginStatus.Faulted);
    }

    /// <summary>
    /// 根据 Id 异步启动插件；重复启动不会再次执行插件启动方法。
    /// </summary>
    public async Task<bool> StartPluginAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        var registration = FindPluginRegistration(id, "启动");
        if (registration is null)
        {
            return false;
        }

        try
        {
            await registration.LifecycleGate
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException exception)
        {
            _logService.Error($"启动插件“{id}”已取消。", exception);
            return false;
        }

        try
        {
            var currentStatus = registration.Status;
            if (currentStatus is PluginStatus.Running or PluginStatus.Starting)
            {
                _logService.Info($"插件已在运行或启动中，忽略重复启动：{id}");
                return true;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                _logService.Info($"启动插件“{id}”已取消，未创建运行令牌。");
                return false;
            }

            if (registration.HasRunCancellation)
            {
                _logService.Info($"插件“{id}”的遗留运行资源尚未清理，正在先执行停止。");
                if (!await StopPluginLockedAsync(registration).ConfigureAwait(false))
                {
                    _logService.Error(
                        $"插件“{id}”无法开始新的运行：上一次运行资源清理失败。");
                    return false;
                }
            }

            if (cancellationToken.IsCancellationRequested)
            {
                _logService.Info($"启动插件“{id}”已取消，未创建运行令牌。");
                return false;
            }

            CancellationTokenSource runCancellation;
            try
            {
                runCancellation = registration.BeginRunCancellation();
            }
            catch (Exception exception)
            {
                registration.SetError(exception);
                UpdatePluginStatus(registration, PluginStatus.Faulted);
                _logService.Error($"创建插件“{id}”运行令牌失败。", exception);
                return false;
            }

            registration.ClearError();
            UpdatePluginStatus(registration, PluginStatus.Starting);
            _logService.Info($"正在启动插件：{id}");

            Task startTask;
            try
            {
                startTask = registration.Plugin.StartAsync(
                    runCancellation.Token);
            }
            catch (Exception exception)
            {
                await HandleFailedStartAsync(
                        registration,
                        startTask: null,
                        exception,
                        startupWasCanceled: false)
                    .ConfigureAwait(false);
                return false;
            }

            try
            {
                await startTask.WaitAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException exception)
                when (cancellationToken.IsCancellationRequested)
            {
                _logService.Info(
                    $"启动插件“{id}”的启动操作已取消，正在清理运行资源。");
                await HandleFailedStartAsync(
                        registration,
                        startTask,
                        exception,
                        startupWasCanceled: true)
                    .ConfigureAwait(false);
                return false;
            }
            catch (Exception exception)
            {
                await HandleFailedStartAsync(
                        registration,
                        startTask,
                        exception,
                        startupWasCanceled: false)
                    .ConfigureAwait(false);
                return false;
            }

            UpdatePluginStatus(registration, PluginStatus.Running);
            _logService.Info($"插件启动成功：{id}");
            return true;
        }
        finally
        {
            registration.LifecycleGate.Release();
        }
    }

    /// <summary>
    /// 根据 Id 异步停止插件；重复停止是安全的。
    /// </summary>
    public async Task<bool> StopPluginAsync(string id)
    {
        var registration = FindPluginRegistration(id, "停止");
        return registration is not null
            && await StopPluginAsync(registration).ConfigureAwait(false);
    }

    /// <summary>
    /// 停止并从活动中移除指定插件。
    /// </summary>
    public async Task<bool> RemovePluginAsync(string id)
    {
        var registration = FindPluginRegistration(id, "移除");
        if (registration is null)
        {
            return false;
        }

        if (!await StopPluginAsync(registration).ConfigureAwait(false))
        {
            return false;
        }

        if (!_registry.TryRemove(id, registration))
        {
            _logService.Error($"移除插件“{id}”失败：插件注册已发生变化。");
            return false;
        }

        _logService.Info($"插件已从活动中移除：{registration.Name}（{id}）");
        return true;
    }

    /// <summary>
    /// 异步停止全部已注册插件。
    /// 各插件的停止任务同时启动；单个插件停止失败或长时间未返回
    /// 不会阻止其他插件进入停止流程。
    /// </summary>
    public async Task StopAllPluginsAsync()
    {
        var registrations = _registry
            .GetAllRegistrations()
            .OrderBy(registration => registration.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var stopTasks = new Task[registrations.Length];
        for (var index = 0; index < registrations.Length; index++)
        {
            stopTasks[index] = StopPluginSafelyAsync(registrations[index]);
        }

        await Task.WhenAll(stopTasks).ConfigureAwait(false);
    }

    private async Task StopPluginSafelyAsync(PluginRegistration registration)
    {
        try
        {
            await StopPluginAsync(registration).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logService.Error(
                $"停止插件“{registration.Id}”时发生未处理异常，已继续停止其他插件。",
                exception);
        }
    }

    private bool ResolveAutoStart(PluginRegistration registration)
    {
        var defaultValue = registration.Plugin.AutoStart;
        if (_configService is null)
        {
            return defaultValue;
        }

        var configKey = AutoStartConfigKeyPrefix + registration.Id;
        var configuredValue = _configService.GetString(configKey, string.Empty);
        if (string.IsNullOrWhiteSpace(configuredValue))
        {
            return defaultValue;
        }

        if (bool.TryParse(configuredValue.Trim(), out var configuredAutoStart))
        {
            if (configuredAutoStart != defaultValue)
            {
                _logService.Info(
                    $"插件“{registration.Id}”使用配置覆盖 AutoStart 默认值："
                    + $"{defaultValue} -> {configuredAutoStart}");
            }

            return configuredAutoStart;
        }

        _logService.Error(
            $"插件“{registration.Id}”的 AutoStart 配置值无效："
            + $"“{configuredValue}”；键：{configKey}。将使用默认值 {defaultValue}。");
        return defaultValue;
    }

    private async Task<bool> StopPluginAsync(PluginRegistration registration)
    {
        await registration.LifecycleGate.WaitAsync().ConfigureAwait(false);

        try
        {
            return await StopPluginLockedAsync(registration).ConfigureAwait(false);
        }
        finally
        {
            registration.LifecycleGate.Release();
        }
    }

    private async Task<bool> StopPluginLockedAsync(
        PluginRegistration registration)
    {
        var currentStatus = registration.Status;
        if (currentStatus == PluginStatus.Stopped
            && !registration.HasRunCancellation)
        {
            _logService.Info($"插件已停止，忽略重复停止：{registration.Id}");
            return true;
        }

        if (currentStatus == PluginStatus.Loaded
            && !registration.HasRunCancellation)
        {
            registration.ClearError();
            UpdatePluginStatus(registration, PluginStatus.Stopped);
            _logService.Info($"插件尚未启动，已标记为停止：{registration.Id}");
            return true;
        }

        UpdatePluginStatus(registration, PluginStatus.Stopping);
        _logService.Info($"正在停止插件：{registration.Id}");

        var cancellationException = registration.CancelRun();
        var stopException = await TryStopPluginAsync(registration)
            .ConfigureAwait(false);

        if (cancellationException is null && stopException is null)
        {
            registration.DisposeRunCancellation();
            registration.ClearError();
            UpdatePluginStatus(registration, PluginStatus.Stopped);
            _logService.Info($"插件停止成功：{registration.Id}");
            return true;
        }

        var failure = CombineExceptions(
            "插件停止未完成。",
            cancellationException,
            stopException);
        registration.SetError(failure);
        UpdatePluginStatus(registration, PluginStatus.Faulted);
        _logService.Error($"插件停止失败：{registration.Id}", failure);
        return false;
    }

    private async Task HandleFailedStartAsync(
        PluginRegistration registration,
        Task? startTask,
        Exception operationException,
        bool startupWasCanceled)
    {
        var cancellationException = registration.CancelRun();
        Exception? startException = operationException;

        if (startTask is not null)
        {
            try
            {
                await startTask.ConfigureAwait(false);
                startException = null;
            }
            catch (Exception exception)
            {
                startException = exception;
            }
        }

        var stopException = await TryStopPluginAsync(registration)
            .ConfigureAwait(false);

        if (cancellationException is null && stopException is null)
        {
            registration.DisposeRunCancellation();

            if (startupWasCanceled)
            {
                registration.ClearError();
                UpdatePluginStatus(registration, PluginStatus.Stopped);
                _logService.Info(
                    $"插件“{registration.Id}”的启动操作已取消并完成清理。");
                return;
            }

            var startFailure = startException ?? operationException;
            registration.SetError(startFailure);
            UpdatePluginStatus(registration, PluginStatus.Faulted);
            _logService.Error($"插件启动失败：{registration.Id}", startFailure);
            return;
        }

        var failure = CombineExceptions(
            "插件启动失败后的运行资源清理未完成。",
            startupWasCanceled ? null : startException,
            cancellationException,
            stopException);
        registration.SetError(failure);
        UpdatePluginStatus(registration, PluginStatus.Faulted);
        _logService.Error(
            $"插件启动失败且清理未完成：{registration.Id}",
            failure);
    }

    private async Task<Exception?> TryStopPluginAsync(
        PluginRegistration registration)
    {
        try
        {
            await registration.Plugin.StopAsync().ConfigureAwait(false);
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private static Exception CombineExceptions(
        string message,
        params Exception?[] exceptions)
    {
        var failures = exceptions
            .OfType<Exception>()
            .ToArray();

        return failures.Length == 1
            ? failures[0]
            : new AggregateException(message, failures);
    }

    private void UpdatePluginStatus(
        PluginRegistration registration,
        PluginStatus newStatus)
    {
        var oldStatus = registration.UpdateStatus(newStatus);
        if (oldStatus == newStatus)
        {
            return;
        }

        var handlers = PluginStatusChanged;
        if (handlers is null)
        {
            return;
        }

        var eventArgs = new PluginStatusChangedEventArgs(
            registration.Id,
            registration.Name,
            oldStatus,
            newStatus,
            registration.LastError);

        foreach (var callback in handlers.GetInvocationList())
        {
            try
            {
                ((EventHandler<PluginStatusChangedEventArgs>)callback)(
                    this,
                    eventArgs);
            }
            catch (Exception exception)
            {
                _logService.Error(
                    $"处理插件“{registration.Id}”状态变化通知时失败。",
                    exception);
            }
        }
    }

    private PluginRegistration? FindPluginRegistration(
        string id,
        string action)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            _logService.Error($"无法{action}插件：Id 不能为空。");
            return null;
        }

        var registration = _registry.GetRegistration(id);
        if (registration is not null)
        {
            return registration;
        }

        _logService.Error($"无法{action}插件：未找到 Id“{id}”。");
        return null;
    }
}

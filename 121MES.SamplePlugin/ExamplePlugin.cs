using System.Windows;
using Mes121.Contracts;
using Mes121.SamplePlugin.Views;

namespace Mes121.SamplePlugin;

/// <summary>
/// 提供一个用于验证插件加载和菜单显示的最小示例插件。
/// </summary>
public sealed class ExamplePlugin : IPlugin
{
    /// <inheritdoc />
    public string Id => "sample.plugin";

    /// <inheritdoc />
    public string Name => "示例插件";

    /// <inheritdoc />
    public FrameworkElement CreateView()
    {
        return new SamplePluginView(
            Name,
            "这是第一个示例插件，可在多个插件之间切换并独立停止。");
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync()
    {
        return Task.CompletedTask;
    }
}

using System.Windows;
using Mes121.Contracts;
using Mes121.SamplePlugin.Views;

namespace Mes121.SamplePlugin;

/// <summary>
/// 第二个示例插件，用于观察多个插件同时加载。
/// </summary>
public sealed class ExamplePluginB : IPlugin
{
    public string Id => "sample.plugin.b";

    public string Name => "示例插件 B";

    public FrameworkElement CreateView()
    {
        return new SamplePluginView(
            Name,
            "这是第二个示例插件，与示例插件 A 使用独立运行状态。");
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        return Task.CompletedTask;
    }
}

/// <summary>
/// 第三个示例插件，用于观察多个插件同时加载。
/// </summary>
public sealed class ExamplePluginC : IPlugin
{
    public string Id => "sample.plugin.c";

    public string Name => "示例插件 C";

    public FrameworkElement CreateView()
    {
        return new SamplePluginView(
            Name,
            "这是第三个示例插件，停止或移除其他插件不会影响它。");
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        return Task.CompletedTask;
    }
}

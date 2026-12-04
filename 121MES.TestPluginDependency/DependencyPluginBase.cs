using System.Windows;
using System.Windows.Controls;
using Mes121.Contracts;

namespace Mes121.TestPluginDependency;

/// <summary>
/// 位于独立程序集中的测试依赖；缺失时用于验证依赖加载错误。
/// </summary>
public abstract class DependencyPluginBase : IPlugin
{
    public abstract string Id { get; }

    public abstract string Name { get; }

    public virtual bool AutoStart => false;

    public FrameworkElement CreateView()
    {
        return new Border
        {
            Child = new TextBlock
            {
                Text = Name
            }
        };
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        return Task.CompletedTask;
    }
}

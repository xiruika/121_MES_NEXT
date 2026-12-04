using Mes121.TestPluginDependency;

namespace Mes121.DependencyTestPlugin;

/// <summary>
/// 依赖独立测试程序集的插件入口。
/// </summary>
public sealed class DependencyPlugin : DependencyPluginBase
{
    public override string Id => "test.dependency";

    public override string Name => "依赖测试插件";
}

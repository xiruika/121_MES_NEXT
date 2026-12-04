using Mes121.Contracts;

namespace Mes121.TestPlugins;

/// <summary>
/// 验证宿主为插件注入上下文且可读写日志与配置。
/// </summary>
// 重新实现 IPlugin，使 Initialize 使用本类的实现而不是接口默认实现。
public sealed class ContextTestPlugin : TestPluginBase, IPlugin
{
    /// <inheritdoc />
    public override string Id => "test.context-injection";

    /// <inheritdoc />
    public override string Name => "插件上下文测试插件";

    /// <inheritdoc />
    public void Initialize(IPluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.LogInfo("ContextTestPlugin.Initialize");
        if (context.GetConfig("PluginContext.Exercise") != "true")
        {
            return;
        }

        context.SaveConfig("PluginContext.TestValue", "available");
        var value = context.GetConfig("PluginContext.TestValue");
        context.LogInfo($"ContextTestPlugin.Value={value}");
    }
}

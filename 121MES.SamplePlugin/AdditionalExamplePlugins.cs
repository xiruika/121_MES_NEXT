namespace Mes121.SamplePlugin;

/// <summary>
/// 第二个示例插件，用于观察多个插件同时加载。
/// </summary>
public sealed class ExamplePluginB : SamplePluginBase
{
    /// <inheritdoc />
    public override string Id => "sample.plugin.b";

    /// <inheritdoc />
    public override string Name => "示例插件 B";

    /// <inheritdoc />
    public override bool AutoStart => false;

    /// <inheritdoc />
    protected override string Description =>
        "这是第二个示例插件，与示例插件 A 使用独立运行状态。";
}

/// <summary>
/// 第三个示例插件，用于观察多个插件同时加载。
/// </summary>
public sealed class ExamplePluginC : SamplePluginBase
{
    /// <inheritdoc />
    public override string Id => "sample.plugin.c";

    /// <inheritdoc />
    public override string Name => "示例插件 C";

    /// <inheritdoc />
    public override bool AutoStart => false;

    /// <inheritdoc />
    protected override string Description =>
        "这是第三个示例插件，停止或移除其他插件不会影响它。";
}

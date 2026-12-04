namespace Mes121.App.ViewModels;

/// <summary>
/// 表示插件没有可显示界面时使用的占位内容。
/// </summary>
public sealed class PluginContentPlaceholder
{
    /// <summary>
    /// 创建插件内容占位信息。
    /// </summary>
    /// <param name="message">需要显示给用户的提示。</param>
    public PluginContentPlaceholder(string message)
    {
        Message = message;
    }

    /// <summary>
    /// 获取占位提示文本。
    /// </summary>
    public string Message { get; }
}

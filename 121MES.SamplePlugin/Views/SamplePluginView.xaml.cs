using System.Windows.Controls;

namespace Mes121.SamplePlugin.Views;

/// <summary>
/// 示例插件界面。
/// </summary>
public partial class SamplePluginView : UserControl
{
    /// <summary>
    /// 初始化示例插件界面。
    /// </summary>
    public SamplePluginView()
        : this(
            "示例插件",
            "该界面由独立插件程序集通过 IPlugin.CreateView() 创建。")
    {
    }

    /// <summary>
    /// 使用指定标题和说明初始化示例插件界面。
    /// </summary>
    /// <param name="title">界面标题。</param>
    /// <param name="description">界面说明。</param>
    public SamplePluginView(string title, string description)
    {
        InitializeComponent();
        TitleText.Text = title;
        DescriptionText.Text = description;
    }
}

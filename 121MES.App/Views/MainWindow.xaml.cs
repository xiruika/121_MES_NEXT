using System.Windows;
using Mes121.Contracts.Logging;

namespace Mes121.App.Views;

public partial class MainWindow : Window
{
    private readonly ILogService? _logService;

    public MainWindow()
    {
        InitializeComponent();
    }

    public MainWindow(ILogService logService)
        : this()
    {
        _logService = logService
            ?? throw new ArgumentNullException(nameof(logService));
    }

    protected override void OnClosed(EventArgs e)
    {
        try
        {
            if (DataContext is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
        catch (Exception exception)
        {
            _logService?.Error(
                "关闭主窗口时释放主窗口 ViewModel 失败。",
                exception);
        }

        base.OnClosed(e);
    }
}

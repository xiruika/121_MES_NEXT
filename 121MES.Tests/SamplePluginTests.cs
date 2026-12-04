using System.Runtime.ExceptionServices;
using System.Threading;
using Mes121.App.Services;
using Mes121.Contracts;
using Mes121.Contracts.Configuration;
using Mes121.Contracts.Logging;
using Mes121.SamplePlugin.ViewModels;
using Mes121.SamplePlugin.Views;
using Xunit;

namespace Mes121.Tests;

public sealed class SamplePluginTests
{
    [Fact]
    public void SamplePlugin_ProvidesMetadataAndView()
    {
        RunOnStaThread(() =>
        {
            var plugin = new Mes121.SamplePlugin.ExamplePlugin();

            Assert.Equal("sample.plugin", plugin.Id);
            Assert.Equal("示例插件", plugin.Name);
            Assert.True(plugin.AutoStart);
            AssertViewUsesViewModel(plugin, "示例插件");
        });
    }

    [Fact]
    public async Task SamplePlugin_CommandUpdatesFeedbackAndLifecycleIsIdempotent()
    {
        var plugin = new Mes121.SamplePlugin.ExamplePlugin();
        var logService = new TestLogService();
        var configService = new TestConfigService();
        var pluginContext = new PluginContext(logService, configService);
        plugin.Initialize(pluginContext);

        SamplePluginViewModel viewModel = null!;
        RunOnStaThread(() =>
        {
            var view = Assert.IsType<SamplePluginView>(plugin.CreateView());
            viewModel = Assert.IsType<SamplePluginViewModel>(view.DataContext);
        });

        viewModel.PerformSampleActionCommand.Execute(null);
        Assert.Contains("RelayCommand", viewModel.Feedback);

        await plugin.StartAsync(CancellationToken.None);
        await plugin.StartAsync(CancellationToken.None);
        Assert.Contains("运行", viewModel.Status);
        Assert.Contains(
            logService.InfoMessages,
            message => message.Contains(
                "示例插件 已启动后台任务",
                StringComparison.Ordinal));
        pluginContext.SaveConfig("SamplePlugin.TestValue", "available");
        Assert.Equal(
            "available",
            pluginContext.GetConfig("SamplePlugin.TestValue"));

        await plugin.StopAsync();
        Assert.Equal("插件已停止。", viewModel.Status);

        await plugin.StopAsync();
        Assert.Equal("插件已停止。", viewModel.Status);
    }

    private static void AssertViewUsesViewModel(
        IPlugin plugin,
        string expectedTitle)
    {
        var view = Assert.IsType<SamplePluginView>(plugin.CreateView());
        var viewModel = Assert.IsType<SamplePluginViewModel>(view.DataContext);

        Assert.Equal(expectedTitle, viewModel.Title);
        Assert.False(string.IsNullOrWhiteSpace(viewModel.Description));
    }

    private static void RunOnStaThread(Action action)
    {
        Exception? exception = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception caughtException)
            {
                exception = caughtException;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (exception is not null)
        {
            ExceptionDispatchInfo.Capture(exception).Throw();
        }
    }

    private sealed class TestLogService : ILogService
    {
        private readonly List<string> _infoMessages = [];

        public IReadOnlyList<string> InfoMessages => _infoMessages;

        public void Info(string message)
        {
            _infoMessages.Add(message);
        }

        public void Error(string message)
        {
        }

        public void Error(Exception exception)
        {
        }

        public void Error(string message, Exception exception)
        {
        }
    }

    private sealed class TestConfigService : IConfigService
    {
        private readonly Dictionary<string, string> _values =
            new(StringComparer.Ordinal);

        public string GetString(string key, string defaultValue)
        {
            return _values.TryGetValue(key, out var value)
                ? value
                : defaultValue;
        }

        public bool SaveString(string key, string value)
        {
            _values[key] = value;
            return true;
        }
    }
}

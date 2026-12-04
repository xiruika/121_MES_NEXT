using System.Runtime.ExceptionServices;
using System.Threading;
using Mes121.Contracts;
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
            var pluginB = new Mes121.SamplePlugin.ExamplePluginB();
            var pluginC = new Mes121.SamplePlugin.ExamplePluginC();

            Assert.Equal("sample.plugin", plugin.Id);
            Assert.Equal("示例插件", plugin.Name);
            Assert.True(plugin.AutoStart);
            AssertViewUsesViewModel(plugin, "示例插件");

            Assert.Equal("sample.plugin.b", pluginB.Id);
            Assert.Equal("示例插件 B", pluginB.Name);
            Assert.False(pluginB.AutoStart);
            AssertViewUsesViewModel(pluginB, "示例插件 B");

            Assert.Equal("sample.plugin.c", pluginC.Id);
            Assert.Equal("示例插件 C", pluginC.Name);
            Assert.False(pluginC.AutoStart);
            AssertViewUsesViewModel(pluginC, "示例插件 C");
        });
    }

    [Fact]
    public async Task SamplePlugin_CommandUpdatesFeedbackAndLifecycleIsIdempotent()
    {
        var plugin = new Mes121.SamplePlugin.ExamplePlugin();
        plugin.Initialize(new TestPluginContext());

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

    private sealed class TestPluginContext : IPluginContext
    {
        public void LogInfo(string message)
        {
        }

        public void LogError(string message, Exception? exception = null)
        {
        }

        public string? GetConfig(string key)
        {
            return null;
        }

        public void SaveConfig(string key, string value)
        {
        }
    }
}

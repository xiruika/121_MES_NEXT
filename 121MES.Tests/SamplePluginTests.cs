using System.Runtime.ExceptionServices;
using System.Threading;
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
            Assert.IsType<SamplePluginView>(plugin.CreateView());

            Assert.Equal("sample.plugin.b", pluginB.Id);
            Assert.Equal("示例插件 B", pluginB.Name);
            Assert.IsType<SamplePluginView>(pluginB.CreateView());

            Assert.Equal("sample.plugin.c", pluginC.Id);
            Assert.Equal("示例插件 C", pluginC.Name);
            Assert.IsType<SamplePluginView>(pluginC.CreateView());
        });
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
}

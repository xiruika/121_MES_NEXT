using System.Windows;
using Mes121.App.Services;
using Mes121.App.Services.Plugins;
using Mes121.Contracts;
using Xunit;

namespace Mes121.Tests;

public sealed class PluginRegistryTests
{
    [Fact]
    public void DuplicateId_IsRejectedCaseInsensitively()
    {
        var registry = new PluginRegistry();
        var firstPlugin = new TestPlugin("registry.single");
        var duplicatePlugin = new TestPlugin("REGISTRY.SINGLE");

        var firstResult = registry.Register(CreateRequest(firstPlugin));
        var duplicateResult = registry.Register(CreateRequest(duplicatePlugin));

        Assert.Equal(PluginRegistrationFailure.None, firstResult.Failure);
        Assert.NotNull(firstResult.Registration);
        Assert.Equal(
            PluginRegistrationFailure.DuplicateId,
            duplicateResult.Failure);
        Assert.Null(duplicateResult.Registration);
        Assert.Single(registry.GetAllPlugins());
        Assert.Same(firstPlugin, registry.GetPluginById("Registry.Single"));
    }

    [Fact]
    public void DuplicateInstance_IsRejectedByReference()
    {
        var registry = new PluginRegistry();
        var plugin = new TestPlugin("registry.instance.first");
        registry.Register(CreateRequest(plugin));

        plugin.Id = "registry.instance.second";
        var result = registry.Register(CreateRequest(plugin));

        Assert.Equal(
            PluginRegistrationFailure.DuplicatePluginInstance,
            result.Failure);
        Assert.Single(registry.GetAllPlugins());
        Assert.Null(registry.GetPluginById("registry.instance.second"));
    }

    [Fact]
    public async Task ConcurrentRegistration_AllowsOnlyOnePluginForSameId()
    {
        var registry = new PluginRegistry();
        var startSignal = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 32)
            .Select(index => Task.Run(
                async () =>
                {
                    await startSignal.Task;
                    var id = index % 2 == 0
                        ? "registry.concurrent"
                        : "REGISTRY.CONCURRENT";
                    return registry.Register(
                        CreateRequest(new TestPlugin(id)));
                }))
            .ToArray();

        startSignal.SetResult(true);
        var results = await Task.WhenAll(tasks);

        Assert.Single(
            results,
            result => result.Failure == PluginRegistrationFailure.None);
        Assert.All(
            results.Where(
                result => result.Failure != PluginRegistrationFailure.None),
            result => Assert.Equal(
                PluginRegistrationFailure.DuplicateId,
                result.Failure));
        Assert.Single(registry.GetAllPlugins());
    }

    [Fact]
    public void BatchRegistration_CommitsAcceptedPluginsAsOneSnapshot()
    {
        var registry = new PluginRegistry();
        var pluginA = new TestPlugin("batch.a");
        var pluginB = new TestPlugin("batch.b");
        var duplicateIdPlugin = new TestPlugin("BATCH.A");
        var sharedInstance = new TestPlugin("batch.shared");

        var results = registry.RegisterBatch(
            [
                CreateRequest(pluginA),
                CreateRequest(duplicateIdPlugin),
                CreateRequest(pluginB),
                CreateRequest(sharedInstance),
                new PluginRegistrationRequest(
                    "batch.shared.duplicate",
                    sharedInstance.Name,
                    sharedInstance)
            ]);

        Assert.Collection(
            results,
            result => Assert.Equal(PluginRegistrationFailure.None, result.Failure),
            result => Assert.Equal(PluginRegistrationFailure.DuplicateId, result.Failure),
            result => Assert.Equal(PluginRegistrationFailure.None, result.Failure),
            result => Assert.Equal(PluginRegistrationFailure.None, result.Failure),
            result => Assert.Equal(
                PluginRegistrationFailure.DuplicatePluginInstance,
                result.Failure));

        var snapshot = registry.GetAllPluginStatuses();
        Assert.IsNotType<Dictionary<string, PluginStatus>>(snapshot);
        Assert.Equal(3, snapshot.Count);
        Assert.Equal(PluginStatus.Loaded, snapshot["BATCH.A"]);
        Assert.Equal(PluginStatus.Loaded, snapshot["batch.b"]);
        Assert.Equal(PluginStatus.Loaded, snapshot["BATCH.SHARED"]);
        Assert.Null(registry.GetPluginById("BATCH.SHARED.DUPLICATE"));
    }

    [Fact]
    public void QueryRemoveAndReRegister_PreserveRegistryInvariants()
    {
        var registry = new PluginRegistry();
        var plugin = new TestPlugin("registry.lifecycle");
        var registration = registry.Register(CreateRequest(plugin)).Registration;

        Assert.NotNull(registration);
        registration.SetError(new InvalidOperationException("查询错误"));
        Assert.Contains(
            "查询错误",
            registry.GetPluginError("REGISTRY.LIFECYCLE"),
            StringComparison.Ordinal);

        Assert.True(
            registry.TryDeactivateLoadedPlugin(
                "Registry.Lifecycle",
                out var removedRegistration));
        Assert.Same(registration, removedRegistration);
        Assert.Empty(registry.GetAllPlugins());
        Assert.Null(registry.GetPluginStatus("registry.lifecycle"));

        var reRegistered = registry.Register(CreateRequest(plugin));
        Assert.Equal(PluginRegistrationFailure.None, reRegistered.Failure);
        Assert.Same(plugin, registry.GetPluginById("registry.lifecycle"));
        Assert.Equal(
            PluginStatus.Loaded,
            registry.GetPluginStatus("REGISTRY.LIFECYCLE"));
        Assert.Null(registry.GetPluginError("registry.lifecycle"));
    }

    private static PluginRegistrationRequest CreateRequest(IPlugin plugin)
    {
        return new PluginRegistrationRequest(
            plugin.Id,
            plugin.Name,
            plugin);
    }

    private sealed class TestPlugin(string id) : IPlugin
    {
        public string Id { get; set; } = id;

        public string Name => Id;

        public bool AutoStart => false;

        public FrameworkElement CreateView()
        {
            return new FrameworkElement();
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
}

using DevTools.Mcp.Catalog.Tests.Harness;
using DevTools.Settings;
using DevTools.Settings.Configs;
using Moq;

namespace DevTools.Mcp.Catalog.Tests;

[TestClass]
public sealed class McpCatalogStoreTests
{
    [TestMethod]
    public async Task ReloadAsync_RaisesCatalogChanged_WhenMetadataUnchanged()
    {
        var catalog = Catalog(Tool("execute_csharp_code"));
        var store = CreateStore(() => catalog);
        var raised = 0;
        store.CatalogChanged += (_, _) => raised++;

        store.EnsureLoaded();
        await store.ReloadAsync();

        Assert.AreEqual(1, raised);
        Assert.HasCount(1, store.RegisteredTools);
    }

    [TestMethod]
    public async Task ReloadAsync_RaisesCatalogChanged_WhenNewToolIdAppears()
    {
        var tools = new List<RegisteredTool> { Tool("execute_csharp_code") };
        var store = CreateStore(() => Catalog(tools.ToArray()));
        var raised = 0;
        store.CatalogChanged += (_, _) => raised++;

        store.EnsureLoaded();
        tools.Add(Tool("execute_python_code"));
        await store.ReloadAsync();

        Assert.AreEqual(1, raised);
        Assert.AreEqual(2, store.RegisteredTools.Count);
    }

    [TestMethod]
    public async Task ReloadAsync_RaisesCatalogChanged_WhenToolIdRemoved()
    {
        var tools = new List<RegisteredTool> { Tool("a"), Tool("b") };
        var store = CreateStore(() => Catalog(tools.ToArray()));
        var raised = 0;
        store.CatalogChanged += (_, _) => raised++;

        store.EnsureLoaded();
        tools.RemoveAt(1);
        await store.ReloadAsync();

        Assert.AreEqual(1, raised);
        Assert.HasCount(1, store.RegisteredTools);
    }

    [TestMethod]
    public async Task TryGetTool_DoesNotWaitForReload()
    {
        using var release = new ManualResetEventSlim();
        var calls = 0;
        var store = CreateStore(() =>
        {
            if (Interlocked.Increment(ref calls) > 1)
                release.Wait();
            return Catalog(Tool("open_document"));
        });
        store.EnsureLoaded();
        var reload = store.ReloadAsync();

        var lookup = Task.Run(() => store.TryGetTool(null, "open_document", out _));
        var finished = await Task.WhenAny(lookup, Task.Delay(TimeSpan.FromSeconds(5)));
        release.Set();
        await reload;

        Assert.AreSame(lookup, finished);
        Assert.IsTrue(await lookup);
    }

    [TestMethod]
    public async Task EnsureLoaded_DoesNotWaitForReload()
    {
        using var release = new ManualResetEventSlim();
        var calls = 0;
        var store = CreateStore(() =>
        {
            if (Interlocked.Increment(ref calls) > 1)
                release.Wait();
            return Catalog(Tool("open_document"));
        });
        store.EnsureLoaded();
        var reload = store.ReloadAsync();

        var lookup = Task.Run(() => store.EnsureLoaded().Count);
        var finished = await Task.WhenAny(lookup, Task.Delay(TimeSpan.FromSeconds(5)));
        release.Set();
        await reload;

        Assert.AreSame(lookup, finished);
        Assert.AreEqual(1, await lookup);
    }

    [TestMethod]
    public async Task ReloadAsync_NewerLoadWins()
    {
        using var release = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        var calls = 0;
        var store = CreateStore(() =>
        {
            var call = Interlocked.Increment(ref calls);
            if (call == 2)
            {
                started.Set();
                release.Wait();
                return Catalog(Tool("stale"));
            }

            return Catalog(Tool(call == 1 ? "first" : "fresh"));
        });
        store.EnsureLoaded();
        var stale = store.ReloadAsync();
        started.Wait(TimeSpan.FromSeconds(5));

        await store.ReloadAsync();
        release.Set();
        await stale;

        Assert.AreEqual("fresh", store.RegisteredTools.Single().Descriptor.Name);
    }

    private static McpCatalogStore CreateStore(Func<RegistryCatalog> catalogFactory)
    {
        var loader = new Mock<ICatalogLoader>();
        loader
            .Setup(l => l.LoadCatalog(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<IReadOnlyCollection<string>>()))
            .Returns(catalogFactory);

        var settings = new Mock<ISettingsService>();
        settings.Setup(s => s.McpRegistryConfig).Returns(new McpRegistryConfig());
        return new McpCatalogStore(loader.Object, settings.Object);
    }

    private static RegistryCatalog Catalog(params RegisteredTool[] tools) => new()
    {
        Tools = tools,
        Resources = [],
    };

    private static RegisteredTool Tool(string name) => McpHostTestHarness.CreateRegisteredTool(name);
}

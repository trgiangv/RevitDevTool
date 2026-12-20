using DevTools.Mcp.Client.Tests.Harness;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.Text.Json;

namespace DevTools.Mcp.Client.Tests;

[TestClass]
public sealed class HostSessionIntegrationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ConnectAsync_ListsToolsAndReturnsHostJson()
    {
        await using var host = await FakeMcpHostPipe.StartAsync(cancellationToken: TestContext.CancellationToken);

        var session = await HostSession.ConnectAsync(
            host.PipeName,
            NullLoggerFactory.Instance,
            NullLogger<HostSession>.Instance,
            TestContext.CancellationToken);

        Assert.IsTrue(session.IsConnected);
        Assert.AreEqual(host.PipeName, session.PipeName);
        Assert.AreEqual("Revit", session.Info.HostApp);

        await using (session)
        {
            var tools = await session.Client.ListToolsAsync(cancellationToken: TestContext.CancellationToken);
            Assert.IsTrue(tools.Any(t => t.ProtocolTool.Name == "echo"));

            var json = await session.CallToolAsync(
                new CallToolRequestParams { Name = "echo", Arguments = new Dictionary<string, JsonElement> { ["message"] = JsonSerializer.SerializeToElement("hi") } },
                TestContext.CancellationToken);
            using var result = JsonDocument.Parse(json);
            Assert.AreEqual("echo:hi", result.RootElement.GetProperty("content")[0].GetProperty("text").GetString());
        }
    }

    [TestMethod]
    public async Task CallToolAsync_fails_clearly_when_the_host_asks_for_input()
    {
        await using var host = await FakeMcpHostPipe.StartAsync(cancellationToken: TestContext.CancellationToken);
        await using var session = await HostSession.ConnectAsync(
            host.PipeName,
            NullLoggerFactory.Instance,
            NullLogger<HostSession>.Instance,
            TestContext.CancellationToken);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => session.CallToolAsync(
            new CallToolRequestParams { Name = "needs_input" },
            TestContext.CancellationToken));

        StringAssert.Contains(error.Message, "ElicitationHandler");
    }

    [TestMethod]
    public async Task ConnectAsync_RaisesCatalogChanged_WhenHostToolListChanges()
    {
        await using var host = await FakeMcpHostPipe.StartAsync(cancellationToken: TestContext.CancellationToken);

        var session = await HostSession.ConnectAsync(
            host.PipeName,
            NullLoggerFactory.Instance,
            NullLogger<HostSession>.Instance,
            TestContext.CancellationToken);

        await using (session)
        {
            var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            session.CatalogChanged += () => changed.TrySetResult();

            Assert.IsTrue(host.AddTool(McpServerTool.Create(
                () => "added",
                new McpServerToolCreateOptions { Name = "added", Description = "Added after connect" })));

            await changed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);
        }
    }
}

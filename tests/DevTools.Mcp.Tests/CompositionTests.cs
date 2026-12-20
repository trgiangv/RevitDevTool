using DevTools.Mcp.Engine.Hosting;
using DevTools.Mcp.Stdio;
using DevTools.Mcp.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.IO.Pipes;
using System.Text.Json;

namespace DevTools.Mcp.Tests;

[TestClass]
public sealed class CompositionTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Resolves_engine()
    {
        using var host = StdioProgram.CreateBuilder(new StdioStreams(Stream.Null, Stream.Null), "DevToolsMcp_Test_Resolve").Build();

        Assert.IsNotNull(host.Services.GetRequiredService<McpEngine>());
        Assert.AreSequenceEqual(["code_mode", "launch_host", "list_hosts", "read_file_info"], host.Services.GetServices<McpServerTool>().Select(tool => tool.ProtocolTool.Name).Order().ToArray());
        Assert.HasCount(2, host.Services.GetServices<McpServerPrompt>());
    }

    [TestMethod]
    public async Task Serves_over_stdio()
    {
        await using var session = await JitSession.StartAsync(TestContext.CancellationToken);

        var tools = await session.Client.ListToolsAsync(cancellationToken: TestContext.CancellationToken);

        Assert.HasCount(4, tools);
    }

    [TestMethod]
    public void Schemas_are_cursor_safe()
    {
        using var host = StdioProgram.CreateBuilder(new StdioStreams(Stream.Null, Stream.Null), "DevToolsMcp_Test_Schema").Build();

        foreach (var tool in host.Services.GetServices<McpServerTool>())
        {
            Assert.IsNull(tool.ProtocolTool.OutputSchema);
            AssertTyped(tool.ProtocolTool.Name, tool.ProtocolTool.InputSchema);
        }
    }

    [TestMethod]
    public async Task Stops_when_input_ends()
    {
        using var host = StdioProgram.CreateBuilder(new StdioStreams(Stream.Null, Stream.Null), "DevToolsMcp_Test_Input").Build();

        await host.RunAsync(TestContext.CancellationToken).WaitAsync(TimeSpan.FromSeconds(15), TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task Stops_on_event()
    {
        var name = $"DevToolsMcp_Test_{Guid.NewGuid():N}";
        using var input = new AnonymousPipeServerStream(PipeDirection.Out);
        using var reader = new AnonymousPipeClientStream(PipeDirection.In, input.ClientSafePipeHandle);
        using var host = StdioProgram.CreateBuilder(new StdioStreams(reader, Stream.Null), name).Build();
        await host.StartAsync(TestContext.CancellationToken);

        using var signal = new EventWaitHandle(false, EventResetMode.ManualReset, name);
        signal.Set();

        await host.WaitForShutdownAsync(TestContext.CancellationToken).WaitAsync(TimeSpan.FromSeconds(15), TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task Finishes_call_before_stop()
    {
        using var calls = new InFlightCalls();
        var options = new McpServerOptions();
        calls.Configure(options);
        var release = new TaskCompletionSource<CallToolResult>();
        var call = options.Filters.Request.CallToolFilters[0]((_, _) => new ValueTask<CallToolResult>(release.Task))(null!, TestContext.CancellationToken);

        Assert.AreEqual(1, calls.Count);
        var idle = calls.WaitIdleAsync(TimeSpan.FromSeconds(10));
        Assert.IsFalse(idle.IsCompleted);

        release.SetResult(new CallToolResult());
        await call;
        await idle.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);

        Assert.AreEqual(0, calls.Count);
    }

    private static void AssertTyped(string path, JsonElement schema)
    {
        if (!schema.TryGetProperty("properties", out var properties))
            return;

        foreach (var property in properties.EnumerateObject())
        {
            var typed = property.Value.TryGetProperty("type", out var type) || property.Value.TryGetProperty("$ref", out _);
            Assert.IsTrue(typed, $"{path}.{property.Name} has no JSON Schema type or $ref.");
            if (typed && type.ValueKind == JsonValueKind.String && type.GetString() == "object")
                AssertTyped($"{path}.{property.Name}", property.Value);
        }
    }
}

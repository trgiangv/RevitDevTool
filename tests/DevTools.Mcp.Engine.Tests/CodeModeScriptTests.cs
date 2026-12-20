using DevTools.Mcp.Engine.Code;
using DevTools.Mcp.Engine.Tests.Support;
using ModelContextProtocol.Protocol;
using System.Text.Json;

namespace DevTools.Mcp.Engine.Tests;

[TestClass]
public sealed class CodeModeScriptTests
{
    private static CallToolResult Text(string text) => new() { Content = [new TextContentBlock { Text = text }] };

    [TestMethod]
    public async Task Program_ProjectsHostResults()
    {
        var calls = new List<string>();
        var host = new ScriptHost().Add(
            7,
            "query_equipment",
            parameters =>
            {
                calls.Add(parameters.Arguments!["category"].GetString()!);
                return Text("host-payload");
            },
            description: "mechanical equipment in the model");

        var value = await host.RunValueAsync("""
            const matched = await search("mechanical equipment");
            const primitive = matched[0];
            const declaration = await describe(primitive.name, primitive.processId);
            const first = await invoke(primitive.name, { category: "Mechanical Equipment" }, primitive.processId);
            const second = await invoke(primitive.name, { category: "Mechanical Equipment" }, primitive.processId);
            return { tool: declaration.name, text: first.content[0].text, again: second.isError !== true };
            """);

        CollectionAssert.AreEqual(new[] { "Mechanical Equipment", "Mechanical Equipment" }, calls);
        Assert.AreEqual("query_equipment", value.GetProperty("tool").GetString());
        Assert.AreEqual("host-payload", value.GetProperty("text").GetString());
        Assert.IsTrue(value.GetProperty("again").GetBoolean());
    }

    [TestMethod]
    public async Task Search_ReturnsWireFields()
    {
        var host = new ScriptHost().Add(7, "ping", _ => Text("ok"));

        var value = await host.RunValueAsync("""return await search("ping", { limit: 3, processId: 7 });""");

        var first = value[0];
        Assert.AreEqual("ping", first.GetProperty("name").GetString());
        Assert.AreEqual(7, first.GetProperty("processId").GetInt32());
        Assert.AreEqual("tool", first.GetProperty("primitiveType").GetString());
    }

    [TestMethod]
    public async Task Search_BadPrimitiveType_Fails()
    {
        var host = new ScriptHost().Add(7, "ping", _ => Text("ok"));

        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            host.RunJsonAsync("""return await search("ping", { primitiveType: "bogus" });"""));

        StringAssert.Contains(error.Message, "primitiveType must be");
    }

    [TestMethod]
    public async Task ReadOnly_RejectsAToolWithoutTheHint()
    {
        var calls = 0;
        var host = new ScriptHost { ReadOnly = true }.Add(7, "ping", _ =>
        {
            calls++;
            return Text("ok");
        });

        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            host.RunJsonAsync("""return await invoke("ping", null, 7);"""));

        StringAssert.Contains(error.Message, "not marked read-only");
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    public async Task ReadOnly_AllowsAToolWithTheHint()
    {
        var host = new ScriptHost { ReadOnly = true }.Add(7, "ping", _ => Text("ok"), readOnlyHint: true);

        var result = await host.RunAsync("""return await invoke("ping", null, 7);""");

        Assert.AreEqual("ok", result.Content.OfType<TextContentBlock>().Single().Text);
    }

    [TestMethod]
    public async Task OneProcess_DoesNotOverlap()
    {
        var entered = 0;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = new ScriptHost().AddAsync(7, "ping", async _ =>
        {
            if (Interlocked.Increment(ref entered) == 1)
                await release.Task;
            return Text("ok");
        });

        var running = host.RunJsonAsync("""await Promise.all([invoke("ping", null, 7), invoke("ping", null, 7)]); return 1;""");
        await WaitUntilAsync(() => Volatile.Read(ref entered) >= 1);
        await Task.Delay(50);
        Assert.AreEqual(1, Volatile.Read(ref entered));
        release.TrySetResult();
        await running;
        Assert.AreEqual(2, Volatile.Read(ref entered));
    }

    [TestMethod]
    public async Task TwoProcesses_Overlap()
    {
        var entered = 0;
        var both = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Func<CallToolRequestParams, Task<Result>> call = async _ =>
        {
            if (Interlocked.Increment(ref entered) == 2)
                both.TrySetResult();
            await both.Task.WaitAsync(TimeSpan.FromSeconds(2));
            return Text("ok");
        };
        var host = new ScriptHost().AddAsync(1, "ping", call).AddAsync(2, "ping", call);

        await host.RunJsonAsync("""await Promise.all([invoke("ping", null, 1), invoke("ping", null, 2)]); return 1;""")
            .WaitAsync(TimeSpan.FromSeconds(2));

        Assert.AreEqual(2, Volatile.Read(ref entered));
    }

    [TestMethod]
    public async Task ThrownBody_KeepsTheFirstInvoke()
    {
        var calls = 0;
        var host = new ScriptHost().Add(7, "ping", _ =>
        {
            if (Interlocked.Increment(ref calls) == 2)
                throw new InvalidOperationException("second failed");
            return Text("ok");
        });

        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => host.RunJsonAsync("""
            await invoke("ping", null, 7);
            await invoke("ping", null, 7);
            return 1;
            """));

        StringAssert.Contains(error.Message, "second failed");
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public async Task Invoke_FailureIsCatchable()
    {
        var host = new ScriptHost().Add(7, "ping", _ => Text("ok"));

        var result = await host.RunAsync("""
            try { await invoke("missing", null, 7); return "none"; }
            catch (e) { return e.message; }
            """);

        StringAssert.Contains(result.Content.OfType<TextContentBlock>().Single().Text, "'missing' was not found");
    }

    [TestMethod]
    public async Task Return_QuoteSurvives()
    {
        var result = await new ScriptHost().RunAsync("""return 'message = "OK";';""");

        Assert.AreEqual("message = \"OK\";", result.Content.OfType<TextContentBlock>().Single().Text);
    }

    [TestMethod]
    public async Task Return_NothingIsEmpty()
    {
        var result = await new ScriptHost().RunAsync("const x = 1;");

        Assert.IsEmpty(result.Content);
    }

    [TestMethod]
    public async Task EmptyCode_Fails()
    {
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => new ScriptHost().RunJsonAsync("  "));
    }

    [TestMethod]
    public async Task ClrAccess_IsOff()
    {
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            new ScriptHost().RunJsonAsync("""System.Console.WriteLine("x");"""));

        StringAssert.Contains(error.Message, "System");
    }

    [TestMethod]
    public async Task Canceled_StopsWaitingForTheHost()
    {
        using var cts = new CancellationTokenSource();
        var release = new TaskCompletionSource<Result>();
        var host = new ScriptHost().AddAsync(7, "ping", _ => release.Task);

        var running = host.RunJsonAsync("""return await invoke("ping", null, 7);""", cts.Token);
        cts.CancelAfter(50);

        await Assert.ThrowsAsync<OperationCanceledException>(() => running);
        release.TrySetResult(Text("late"));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
            await Task.Delay(20);

        Assert.IsTrue(condition());
    }
}

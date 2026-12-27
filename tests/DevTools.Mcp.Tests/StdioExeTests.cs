using DevTools.Mcp.Client.Tests.Harness;
using DevTools.Mcp.Tests.Support;
using DevTools.Tests.Aot;
using ModelContextProtocol.Extensions.Skills;

namespace DevTools.Mcp.Tests;

[TestClass]
public sealed class StdioExeTests
{
    private static AotPublishResult _publish = null!;

    public TestContext TestContext { get; set; } = null!;

    [ClassInitialize]
    public static async Task Publish(TestContext context) => _publish = await McpPublish.GetAsync();

    [TestMethod]
    public async Task Lists_tools_and_skills()
    {
        await using var exe = await StartAsync();

        var tools = await exe.Client.ListToolsAsync(cancellationToken: TestContext.CancellationToken);
        var skills = await exe.Client.ListSkillsAsync(cancellationToken: TestContext.CancellationToken);

        Assert.AreSequenceEqual(["code_mode", "launch_host", "list_hosts", "read_file_info"], tools.Select(tool => tool.Name).Order().ToArray());
        Assert.AreSequenceEqual(["addin-development", "autocad-automation", "revit-automation"], skills.Select(skill => skill.Name).Order().ToArray());
    }

    [TestMethod]
    public async Task Finds_host_pipe()
    {
        await using var host = await FakeMcpHostPipe.StartAsync(discoverable: true, cancellationToken: TestContext.CancellationToken);
        await using var exe = await StartAsync();

        await HostCalls.WaitForHostAsync(exe.Client, TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task Calls_host_tool()
    {
        await using var host = await FakeMcpHostPipe.StartAsync(discoverable: true, cancellationToken: TestContext.CancellationToken);
        await using var exe = await StartAsync();
        await HostCalls.WaitForHostAsync(exe.Client, TestContext.CancellationToken);

        var text = await HostCalls.RunAsync(exe.Client, HostCalls.EchoScript, TestContext.CancellationToken);

        StringAssert.Contains(text, "echo:hi");
    }

    [TestMethod]
    public async Task Exits_on_stop_event()
    {
        await using var exe = await StartAsync();
        using var signal = new EventWaitHandle(false, EventResetMode.ManualReset, exe.ShutdownEvent);

        signal.Set();

        Assert.AreEqual(0, await exe.WaitForExitAsync(TimeSpan.FromSeconds(15), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task Exits_when_input_ends()
    {
        await using var exe = await StartAsync();

        exe.CloseInput();

        Assert.AreEqual(0, await exe.WaitForExitAsync(TimeSpan.FromSeconds(15), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task Js_runs_like_jit()
    {
        await using var exe = await StartAsync();
        await using var jit = await JitSession.StartAsync(TestContext.CancellationToken);

        var aot = await HostCalls.RunAsync(exe.Client, HostCalls.PureScript, TestContext.CancellationToken);
        var expected = await HostCalls.RunAsync(jit.Client, HostCalls.PureScript, TestContext.CancellationToken);

        StringAssert.Contains(aot, "\"sum\":6");
        Assert.AreEqual(expected, aot);
    }

    [TestMethod]
    public async Task Dwg_reads_like_jit()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"DevToolsDwg_{Guid.NewGuid():N}")).FullName;
        try
        {
            var dwg = Environment.GetEnvironmentVariable("DEVTOOLS_TEST_DWG") is { Length: > 0 } custom && File.Exists(custom)
                ? custom
                : SampleDwg.Create(folder);

            await using var exe = await StartAsync();
            await using var jit = await JitSession.StartAsync(TestContext.CancellationToken);
            var arguments = new Dictionary<string, object?> { ["filePath"] = dwg, ["detail"] = "full" };

            var aot = await exe.Client.CallToolAsync("read_file_info", arguments, cancellationToken: TestContext.CancellationToken);
            var expected = await jit.Client.CallToolAsync("read_file_info", arguments, cancellationToken: TestContext.CancellationToken);

            Assert.IsTrue(aot.IsError is not true, HostCalls.Text(aot));
            Assert.AreEqual(HostCalls.Text(expected), HostCalls.Text(aot));
            StringAssert.Contains(HostCalls.Text(aot), "Walls");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
    private async Task<StdioExe> StartAsync()
    {
        if (_publish.SkipReason is { } reason)
            Assert.Inconclusive(reason);

        return await StdioExe.StartAsync(_publish.ExePath!, TestContext.CancellationToken);
    }
}

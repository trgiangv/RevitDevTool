using DevTools.Execution.Interfaces;
using DevTools.Execution.Models;
using DevTools.Execution.Providers.IronPython;
using Moq;

namespace DevTools.Execution.Tests;

[TestClass]
public sealed class IronPythonDebugSessionTests : IronPythonSessionTestBase
{
    private readonly string _root = ExecutionTestHelpers.CreateTempDirectory("ipy-debug");

    [TestCleanup]
    public void DeleteRoot() => Directory.Delete(_root, recursive: true);

    [TestMethod]
    public async Task Disconnect_frees_stopped_script()
    {
        var script = await StartAsync();
        using var client = Attach(script);
        var run = RunUntilStop(script, client);

        client.Disconnect();

        await AssertEndsAsync(run);
    }

    [TestMethod]
    public async Task Lost_client_frees_stopped_script()
    {
        var script = await StartAsync();
        using var client = Attach(script);
        var run = RunUntilStop(script, client);

        client.Dispose();

        await AssertEndsAsync(run);
    }

    [TestMethod]
    public async Task Client_attaches_again_after_loss()
    {
        var script = await StartAsync();
        using (var first = Attach(script))
        {
            var run = RunUntilStop(script, first);
            first.Dispose();
            await AssertEndsAsync(run);
        }

        using var second = Attach(script);
        var again = RunUntilStop(script, second);
        second.Disconnect();
        await AssertEndsAsync(again);
    }

    [TestMethod]
    public async Task Code_without_source_is_traced()
    {
        var script = await StartAsync();
        File.WriteAllText(script, "import pydevd\ncode = compile('x = 1', 'no_such_file.py', 'exec')\ndb = pydevd.get_global_debugger()\nassert db.collect_try_except_info(code) == []\nassert db.collect_return_info(code) == []\n");

        var result = IronPythonExecutor.Execute(script, _root, Mock.Of<IIronPythonBridge>(), Initializer);

        Assert.IsTrue(result.Success, result.Message);
    }

    private async Task<string> StartAsync()
    {
        Pydevd.EnsureInstalled();
        await Initializer.InitializeAsync();
        var script = Path.Combine(_root, "loop_ipy_script.py");
        File.WriteAllText(script, "total = 0\nfor i in range(3):\n    total += i\n");
        return script;
    }

    private DapClient Attach(string script)
    {
        var client = new DapClient(Endpoints.IronPython.Port);
        client.Attach(script, line: 3);
        return client;
    }

    private Task<ExecutionResult> RunUntilStop(string script, DapClient client)
    {
        var run = Task.Run(() => IronPythonExecutor.Execute(script, _root, Mock.Of<IIronPythonBridge>(), Initializer));
        client.WaitForStop();
        return run;
    }

    private static async Task AssertEndsAsync(Task<ExecutionResult> run)
    {
        Assert.AreSame(run, await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(10))), "The script is still stopped.");
        var result = await run;
        Assert.IsTrue(result.Success, result.Message);
    }
}

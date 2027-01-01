using DevTools.Execution.External.Mcp.BuiltIn;
using DevTools.Execution.External.Testing;
using DevTools.Execution.Models;
using DevTools.Execution.Providers;
using DevTools.Execution.Providers.Python;
using DevTools.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Moq;
using Python.Runtime;
using System.Diagnostics;
using System.Text.Json;

namespace DevTools.Execution.Tests;

[TestClass]
[DoNotParallelize]
public sealed class PythonHardUseTests
{
    public TestContext TestContext { get; set; } = null!;

    private PythonInitializer _python = null!;
    private string _folder = null!;

    [TestInitialize]
    public async Task Initialize()
    {
        _python = await ExecutionTestHelpers.EnsurePixiPythonInitializedAsync();
        _folder = ExecutionTestHelpers.CreateTempDirectory("python-hard");
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_folder, recursive: true);

    [TestMethod]
    public async Task Edited_module_in_plain_folder_reloads()
    {
        Write("lib/helper.py", "value = 1");
        var script = Write("main_script.py", "from lib import helper\nassert helper.value == 1, helper.value");
        AssertSuccess(await RunAsync(script));

        Write("lib/helper.py", "value = 22");
        Write("main_script.py", "from lib import helper\nassert helper.value == 22, helper.value");

        AssertSuccess(await RunAsync(script));
    }

    [TestMethod]
    public async Task Each_folder_gets_its_own_module()
    {
        Write("a/shared_helper.py", "value = 'a'");
        Write("b/shared_helper.py", "value = 'b'");
        var first = Write("a/main_script.py", "import shared_helper\nassert shared_helper.value == 'a'");
        var second = Write("b/main_script.py", "import shared_helper\nassert shared_helper.value == 'b', shared_helper.value");

        AssertSuccess(await RunAsync(first));
        AssertSuccess(await RunAsync(second));
    }

    [TestMethod]
    public async Task Deleted_module_is_gone()
    {
        var helper = Write("old_helper.py", "value = 1");
        var script = Write("main_script.py", "import old_helper");
        AssertSuccess(await RunAsync(script));

        File.Delete(helper);

        Assert.IsFalse((await RunAsync(script)).Success);
    }

    [TestMethod]
    [DataRow("import sys; sys.exit()", true)]
    [DataRow("import sys; sys.exit(0)", true)]
    [DataRow("import sys; sys.exit(3)", false)]
    public async Task Exit_code_decides_success(string code, bool success)
    {
        Assert.AreEqual(success, (await RunAsync(Write("main_script.py", code))).Success);
        Assert.AreEqual(!success, (await RunCodeAsync(code)).IsError == true);
    }

    [TestMethod]
    public async Task Failure_names_file_and_line()
    {
        Write("live_helper.py", "def f():\n    raise ValueError('broken')");
        var result = await RunAsync(Write("main_script.py", "import live_helper\nlive_helper.f()"));

        Assert.Contains("live_helper.py\", line 2", result.Message);
        Assert.Contains("main_script.py\", line 2", result.Message);
    }

    [TestMethod]
    public async Task Endless_thread_does_not_block_exit()
    {
        var script = Write("main.py", $"import threading\nthreading.Thread(target=threading.Event().wait).start()\n{PythonEmbedded.StopScript}");
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(_python.Provider!.PythonHome, "python.exe"), $"-I \"{script}\"") { UseShellExecute = false })!;
        try
        {
            await process.WaitForExitAsync(TestContext.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
            Assert.AreEqual(0, process.ExitCode);
        }
        finally
        {
            if (!process.HasExited) process.Kill();
        }
    }

    [TestMethod]
    public async Task Script_runs_as_main() =>
        AssertSuccess(await RunAsync(Write("main_script.py", "assert __name__ == '__main__', __name__")));

    [TestMethod]
    public async Task Streams_and_folder_are_restored()
    {
        var before = Eval("__import__('os').getcwd()");
        AssertSuccess(await RunAsync(Write("main_script.py", """
            import builtins, io, os, sys
            os.chdir(os.path.dirname(__file__))
            sys.stdout = sys.stderr = io.StringIO()
            builtins.print = None
            """)));

        Assert.AreEqual(before, Eval("__import__('os').getcwd()"));
        Assert.AreEqual("False", Eval("str(type(__import__('sys').stdout).__name__ == 'StringIO')"));
        Assert.AreEqual("True", Eval("str(callable(__import__('builtins').print))"));
    }

    [TestMethod]
    public async Task Print_writes_to_the_given_file()
    {
        var target = Path.Combine(_folder, "out.txt");
        var code = $"with open(r'{target}', 'w', encoding='utf-8') as f:\n    print('đường', 2, sep=None, file=f)";

        await RunCodeAsync(code);
        Assert.AreEqual("đường 2", File.ReadAllText(target).Trim());
        File.Delete(target);

        AssertSuccess(await RunAsync(Write("main_script.py", code)));
        Assert.AreEqual("đường 2", File.ReadAllText(target).Trim());
    }

    [TestMethod]
    public async Task Failure_names_the_line()
    {
        var result = await RunCodeAsync("x = 1\ny = 2\nraise ValueError('boom')");

        Assert.Contains("line 3", Text(result));
        Assert.Contains("boom", Text(result));
    }

    [TestMethod]
    public async Task Runs_do_not_overlap()
    {
        Write("slow_helper.py", "value = 1");
        var slow = Write("main_script.py", """
            import sys, time
            import slow_helper
            time.sleep(0.5)
            assert 'slow_helper' in sys.modules, 'module removed by another run'
            """);
        var other = Write("other_script.py", "pass");

        var running = Task.Run(() => RunAsync(slow));
        await Task.Delay(200, TestContext.CancellationToken);
        var second = Task.Run(() => RunAsync(other));

        AssertSuccess(await running);
        AssertSuccess(await second);
    }

    [TestMethod]
    public void Each_test_folder_gets_its_own_helper()
    {
        foreach (var name in new[] { "a", "b" })
        {
            Write($"{name}/support_helper.py", $"value = '{name}'");
            Write($"{name}/conftest.py", "");
            Write($"{name}/test_it.py", $"import support_helper\ndef test_it():\n    assert support_helper.value == '{name}'");
        }

        foreach (var name in new[] { "a", "b", "a" })
        {
            var root = Path.Combine(_folder, name);
            var response = new PytestExecutionService(_python).Run(new PytestRunRequest(root, root, ["test_it.py"], ["-p", "no:cacheprovider"]));

            Assert.AreEqual(1, response.Summary.Passed, JsonSerializer.Serialize(response));
            Assert.IsFalse(Eval("str(__import__('sys').path)").Contains(Path.GetFileName(_folder) + @"\\a\\"));
        }
    }

    [TestMethod]
    public async Task Package_changes_wait_for_each_other()
    {
        var path = Path.Combine(PixiEnvironmentProvider.PixiProjectDir, "changes.lock");
        using var patience = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        using (new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                PixiEnvironmentProvider.RunPixiAsync(["add", "--help"], cancellationToken: patience.Token));

        Assert.AreEqual(0, await PixiEnvironmentProvider.RunPixiAsync(["add", "--help"], cancellationToken: TestContext.CancellationToken));
    }

    [TestMethod]
    [DataRow("requests>=2.0", false)]
    [DataRow("requests>=99", true)]
    [DataRow("winloop; sys_platform == 'linux'", false)]
    public async Task Only_missing_packages_are_requested(string requirement, bool expected)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_folder, "Dự án")).FullName;
        var script = Path.Combine(folder, "main_script.py");
        File.WriteAllText(script, $"# /// script\n# dependencies = [\"{requirement}\", \"absent-package\"]\n# ///\n");

        var missing = await PythonDepsManager.ResolveDependenciesAsync(new ListedProvider(_python.Provider!.PythonHome), script, TestContext.CancellationToken);

        Assert.Contains("absent-package", missing);
        Assert.HasCount(expected ? 2 : 1, missing);
    }

    [TestMethod]
    public async Task Parser_error_keeps_the_path()
    {
        var script = Write("Dự án/main_script.py", "");
        File.WriteAllBytes(script, [0x23, 0xff, 0xfe, 0x0a]);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            PythonDepsManager.ResolveDependenciesAsync(new ListedProvider(_python.Provider!.PythonHome), script, TestContext.CancellationToken));

        Assert.Contains("must be UTF-8", error.Message);
    }

    [TestMethod]
    [DataRow("value = []; value.append(value)")]
    [DataRow("value = [float('nan'), float('inf')]")]
    [DataRow("value = {(1, 2): 'tuple key'}")]
    [DataRow("value = ['\\ud800']")]
    public void Any_value_can_be_logged(string code)
    {
        using var stream = new MemoryStream();
        using (Py.GIL())
        {
            using var scope = Py.CreateScope();
            scope.Exec(code);
            using var value = scope.Get("value");
            using var writer = new Utf8JsonWriter(stream);
            new PythonJsonSerializer().WriteJson(writer, value, 4, 50);
        }

        var json = System.Text.Encoding.UTF8.GetString(stream.ToArray());
        Assert.DoesNotContain("$error", json);
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(_folder, name.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private Task<ExecutionResult> RunAsync(string script) =>
        new PythonExecutionStrategy(script, Path.GetDirectoryName(script)!, _python, ExecutionTestHelpers.InlineHostContext(), NullLogger<PythonExecutionStrategy>.Instance)
            .ExecuteAsync(cancellationToken: TestContext.CancellationToken);

    private async Task<CallToolResult> RunCodeAsync(string code)
    {
        var tool = new PythonCodeTool(_python, ExecutionTestHelpers.InlineHostContext(), Mock.Of<IHostAppInfo>());
        return await tool.ServerTool.InvokeAsync(
            new RequestContext<CallToolRequestParams>(
                Mock.Of<McpServer>(),
                new JsonRpcRequest { Method = "tools/call", Id = new RequestId("1") },
                new CallToolRequestParams
                {
                    Name = tool.Name,
                    Arguments = new Dictionary<string, JsonElement> { ["code"] = JsonSerializer.SerializeToElement(code) },
                }),
            TestContext.CancellationToken);
    }

    private static string Eval(string expression)
    {
        using (Py.GIL())
        {
            using var scope = Py.CreateScope();
            return scope.Eval(expression).As<string>();
        }
    }

    private static string Text(CallToolResult result) => result.Content.OfType<TextContentBlock>().Single().Text;

    private sealed class ListedProvider(string home) : PyEnvironmentProvider
    {
        public override PythonBackend Backend => PythonBackend.Pixi;
        public override string PythonExe => Path.Combine(home, "python.exe");
        protected override Task<string> ResolvePythonHomeAsync() => Task.FromResult(home);
        public override Task SetupEnvironmentAsync() => EnsurePythonHomeAsync();

        public override async Task<string> GetListJsonAsync(CancellationToken cancellationToken = default)
        {
            await EnsurePythonHomeAsync();
            return """[{"name":"requests","version":"2.32.0"}]""";
        }

        public override Task InstallPackagesAsync(IEnumerable<string> packages, IProgress<string> progress, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static void AssertSuccess(ExecutionResult result) => Assert.IsTrue(result.Success, result.Message);
}

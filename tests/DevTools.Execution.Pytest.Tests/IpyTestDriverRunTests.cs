using DevTools.Execution.Abstractions;
using DevTools.Execution.Diagnostics;
using DevTools.Execution.External.Handlers;
using DevTools.Execution.External.Testing;
using DevTools.Execution.Interfaces;
using DevTools.Execution.Models;
using DevTools.Execution.Providers.IronPython;
using DevTools.Hosting;
using DevTools.Ipc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Text;
using System.Text.Json;

namespace DevTools.Execution.Tests;

[TestClass]
public sealed class IpyTestDriverRunTests
{
    private readonly string _workspace = ExecutionTestHelpers.CreateTempDirectory("ipy-drive");
    private readonly IronPythonInitializer _initializer = new(
        Mock.Of<IIronPythonBridge>(),
        new DebugEndpoints(),
        NullLogger<IronPythonInitializer>.Instance);

    public TestContext TestContext { get; set; } = null!;

    public IpyTestDriverRunTests()
    {
        PythonEmbedded.Configure(HostApp.Revit);
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        await _initializer.ShutdownAsync();
        Directory.Delete(_workspace, recursive: true);
    }

    [TestMethod]
    public async Task Nearest_helper_wins_in_tests()
    {
        Write("tests/utils.py", "NAME = 'parent'");
        Write("tests/unit/utils.py", "NAME = 'sibling'");
        Write("tests/unit/test_a_ipy.py", Case("import utils", "self.assertEqual('sibling', utils.NAME)"));

        var response = await RunAsync("tests/unit/test_a_ipy.py");

        AssertAllPassed(response, 1);
    }

    [TestMethod]
    public async Task Second_folder_gets_own_helper()
    {
        Write("a/utils.py", "NAME = 'a'");
        Write("b/utils.py", "NAME = 'b'");
        Write("a/test_a_ipy.py", Case("import utils", "self.assertEqual('a', utils.NAME)"));
        Write("b/test_b_ipy.py", Case("import utils", "self.assertEqual('b', utils.NAME)"));

        var response = await RunAsync("a/test_a_ipy.py", "b/test_b_ipy.py");

        AssertAllPassed(response, 2);
    }

    [TestMethod]
    [DataRow("import not_there", "not_there")]
    [DataRow("raise ValueError('bad setup')", "bad setup")]
    [DataRow("import sys\nsys.exit(0)", "SystemExit: 0")]
    [DataRow("import sys\nsys.exit(4)", "SystemExit: 4")]
    public async Task Load_failure_names_the_file(string header, string expected)
    {
        Write("test_a_ipy.py", Case(header, "pass"));

        var response = await RunAsync("test_a_ipy.py");

        var error = Assert.ContainsSingle(response.CollectionErrors);
        Assert.AreEqual("test_a_ipy.py", error.NodeId);
        Assert.EndsWith("test_a_ipy.py", error.Path, StringComparison.Ordinal);
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Unprintable_error_keeps_other_results()
    {
        Write("test_a_ipy.py", """
            import unittest
            class Broken(Exception):
                def __str__(self):
                    raise ValueError('inside str')
            class T(unittest.TestCase):
                def test_a(self):
                    raise Broken()
                def test_b(self):
                    pass
            """);

        var response = await RunAsync("test_a_ipy.py");

        Assert.AreEqual(1, response.Summary.Passed);
        Assert.AreEqual(1, response.Summary.Errors);
        var broken = response.Results.Single(r => r.Outcome == "error");
        Assert.Contains("Broken", broken.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Stream_helpers_work_in_tests()
    {
        Write("test_a_ipy.py", Case("import sys", "sys.stdout.writelines(['a', 'b']); sys.stdout.encoding"));

        var response = await RunAsync("test_a_ipy.py");

        AssertAllPassed(response, 1);
        Assert.AreEqual("ab", response.Results[0].Stdout);
    }

    [TestMethod]
    public async Task Print_is_captured_per_test()
    {
        Write("test_a_ipy.py", Case("", "print('from the test')"));

        var response = await RunAsync("test_a_ipy.py");

        Assert.Contains("from the test", response.Results[0].Stdout, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Print_outside_tests_is_captured()
    {
        Write("test_a_ipy.py", """
            import unittest
            print('at import')
            class T(unittest.TestCase):
                @classmethod
                def setUpClass(cls):
                    print('in setup')
                def test_a(self):
                    print('in a')
                def test_b(self):
                    print('in b')
            """);

        var response = await RunAsync("test_a_ipy.py");

        AssertAllPassed(response, 2);
        Assert.AreEqual("at import\nin setup\nin a\n", response.Results[0].Stdout.Replace("\r\n", "\n"));
        Assert.AreEqual("in b\n", response.Results[1].Stdout.Replace("\r\n", "\n"));
    }

    [TestMethod]
    public async Task Broken_import_keeps_its_print()
    {
        Write("test_a_ipy.py", "print('before the error')\nraise ValueError('broken')");

        var response = await RunAsync("test_a_ipy.py");

        Assert.Contains("before the error", response.CollectionErrors[0].Traceback, StringComparison.Ordinal);
    }
    [TestMethod]
    public async Task Class_skip_keeps_class_nodeid()
    {
        Write("test_a_ipy.py", """
            import unittest
            class T(unittest.TestCase):
                @classmethod
                def setUpClass(cls):
                    raise unittest.SkipTest('no document')
                def test_a(self):
                    pass
            """);

        var response = await RunAsync("test_a_ipy.py");

        var skipped = Assert.ContainsSingle(response.Results);
        Assert.AreEqual("test_a_ipy.py::T", skipped.NodeId);
    }

    [TestMethod]
    public async Task Module_setup_failure_names_file()
    {
        Write("test_a_ipy.py", Case("def setUpModule():\n    raise ValueError('no model')", "pass"));

        var response = await RunAsync("test_a_ipy.py");

        Assert.AreEqual("test_a_ipy.py", response.CollectionErrors[0].NodeId);
    }

    [TestMethod]
    public async Task Subtest_nodeid_keeps_dotted_values()
    {
        Write("test_a_ipy.py", """
            import unittest
            class T(unittest.TestCase):
                def test_a(self):
                    with self.subTest(size=1.5):
                        self.fail('small')
            """);

        var response = await RunAsync("test_a_ipy.py");

        Assert.AreEqual("test_a_ipy.py::T::test_a (size=1.5)", response.Results[0].NodeId);
    }

    [TestMethod]
    public async Task Non_ascii_test_file()
    {
        Write("Mô hình/phụ_trợ.py", "NAME = u'tường'");
        Write("Mô hình/test_tường_ipy.py", Case("import phụ_trợ", "print(phụ_trợ.NAME); self.fail(phụ_trợ.NAME)"));

        var response = await RunAsync("Mô hình/test_tường_ipy.py");

        var failed = Assert.ContainsSingle(response.Results);
        Assert.Contains("tường", failed.Message, StringComparison.Ordinal);
        Assert.Contains("tường", failed.Stdout, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Two_callers_get_own_results()
    {
        Write("test_a_ipy.py", Case("", "pass"));
        Write("test_b_ipy.py", Case("", "pass"));
        var service = new IpyTestExecutionService(Factory(delayMilliseconds: 200));

        var responses = await Task.WhenAll(
            service.RunAsync(Request("test_a_ipy.py"), TestContext.CancellationToken),
            service.RunAsync(Request("test_b_ipy.py"), TestContext.CancellationToken));

        Assert.AreEqual("test_a_ipy.py::T::test_a", Assert.ContainsSingle(responses[0].Results).NodeId);
        Assert.AreEqual("test_b_ipy.py::T::test_a", Assert.ContainsSingle(responses[1].Results).NodeId);
    }

    [TestMethod]
    public async Task Leftover_result_is_not_reported()
    {
        Write("test_a_ipy.py", Case("", "pass"));
        var ioPaths = IpyTestExecutionService.CreateDriverIoPaths(
            Path.GetDirectoryName(PythonEmbedded.IpyTestDriverScriptPath)!,
            Environment.ProcessId);
        await File.WriteAllTextAsync(
            ioPaths.ResultPath,
            """{"engine":"old","results":[],"collection_errors":[]}""",
            TestContext.CancellationToken);
        var strategy = new Mock<IExecutionStrategy>();
        strategy.Setup(s => s.ExecuteAsync(It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ExecutionResult.Failed("host refused"));
        var factory = new Mock<IScriptExecutionStrategyFactory>();
        factory.Setup(f => f.Create(It.IsAny<ExecutionMode>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns(strategy.Object);

        var response = await new IpyTestExecutionService(factory.Object)
            .RunAsync(Request("test_a_ipy.py"), TestContext.CancellationToken);

        Assert.AreEqual("host refused", Assert.ContainsSingle(response.CollectionErrors).Message);
    }

    [TestMethod]
    public async Task Cancelled_run_says_cancelled()
    {
        Write("test_a_ipy.py", Case("", "pass"));
        var handler = new IpyTestRequestHandler(new IpyTestExecutionService(Factory()));
        var request = Request("test_a_ipy.py") with { Sender = new ProtocolSender("test", PytestProtocol.Range) };
        var parameters = JsonSerializer.SerializeToElement(request);

        var message = await handler.HandleAsync(
            "1", PytestBridgeMethods.IpyTestsRun, parameters, (_, _) => { }, new CancellationToken(canceled: true));

        var body = message.Result!.Value.Deserialize<PytestRunResponse>(
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Contains("cancelled", body.CollectionErrors[0].Message, StringComparison.OrdinalIgnoreCase);
    }

    private static string Case(string header, string body) =>
        $"{header}\nimport unittest\nclass T(unittest.TestCase):\n    def test_a(self):\n        {body}\n";

    private static void AssertAllPassed(PytestRunResponse response, int count)
    {
        var problems = string.Join(
            Environment.NewLine,
            response.Results.Select(r => r.Traceback).Concat(response.CollectionErrors.Select(e => e.Traceback)));
        Assert.AreEqual(count, response.Summary.Passed, problems);
        Assert.AreEqual(0, response.ExitCode, problems);
    }

    private void Write(string relativePath, string text)
    {
        var path = Path.GetFullPath(Path.Combine(_workspace, relativePath));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, Encoding.UTF8);
    }

    private PytestRunRequest Request(params string[] nodeIds) => new(_workspace, _workspace, nodeIds, []);

    private Task<PytestRunResponse> RunAsync(params string[] nodeIds) =>
        new IpyTestExecutionService(Factory()).RunAsync(Request(nodeIds), TestContext.CancellationToken);

    private IScriptExecutionStrategyFactory Factory(int delayMilliseconds = 0)
    {
        var host = new Mock<IHostContextExecutor>();
        var turn = new SemaphoreSlim(1);
        host.Setup(h => h.ExecuteAsync(It.IsAny<Func<ExecutionResult>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<ExecutionResult>, CancellationToken>(async (handler, token) =>
            {
                await Task.Delay(delayMilliseconds, token);
                await turn.WaitAsync(token);
                try
                {
                    return handler();
                }
                finally
                {
                    turn.Release();
                }
            });

        var factory = new Mock<IScriptExecutionStrategyFactory>();
        factory.Setup(f => f.Create(ExecutionMode.IronPython, It.IsAny<string>(), It.IsAny<string>()))
            .Returns<ExecutionMode, string, string>((_, script, root) => new IronPythonExecutionStrategy(
                script,
                root,
                _initializer,
                Mock.Of<IIronPythonBridge>(),
                host.Object,
                NullLogger<IronPythonExecutionStrategy>.Instance));
        return factory.Object;
    }
}

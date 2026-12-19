using DevTools.Testing.Abstractions.Contracts;
using System.Text.Json;

namespace DevTools.Testing.Transport.Tests;

[TestClass]
public sealed class ProcessTestRunnerClientTests
{
    [TestMethod]
    public void Run_invokes_run_with_full_execute_json()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DevTools", "TestingTransport", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var argsPath = Path.Combine(directory, "args.txt");
        var stdinPath = Path.Combine(directory, "stdin.json");
        var capturePath = Path.Combine(directory, "capture.ps1");
        var runnerPath = Path.Combine(directory, "fake-runner.cmd");
        var runId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var response = new TestRunResponse(
            runId,
            TestFrameworkId.NUnit,
            "gen-1",
            [
                new TestCaseResult(
                    "opaque-id",
                    "Pass",
                    "Passed",
                    1.5,
                    null,
                    null,
                    "ok",
                    null,
                    [],
                    []),
            ],
            false,
            null,
            null);
        var json = JsonSerializer.Serialize(
            new TestRunnerStreamMessage(Response: response),
            TestingJsonContext.Default.TestRunnerStreamMessage);
        File.WriteAllText(Path.Combine(directory, "response.json"), json);
        File.WriteAllText(capturePath, """
            $out = Join-Path $PSScriptRoot 'stdin.json'
            $stdin = [Console]::OpenStandardInput()
            $buffer = New-Object IO.MemoryStream
            $stdin.CopyTo($buffer)
            [IO.File]::WriteAllBytes($out, $buffer.ToArray())
            """);
        File.WriteAllText(runnerPath, $"""
            @echo off
            echo %* > "{argsPath}"
            powershell -NoProfile -File "{capturePath}"
            type "{Path.Combine(directory, "response.json")}"
            """);

        var observed = new List<TestEvent>();
        using var client = new ProcessTestRunnerClient(runnerPath);
        var result = client.Run(
            new TestRunRequest(
                runId,
                TestFrameworkId.NUnit,
                new TestAssemblyReference(@"C:\tests\Sample.dll"),
                TestSelection.FromTestIds(["opaque-id"])),
            new TestHostOptions("Revit", "2025", false, 60, 180),
            observed.Add);

        Assert.AreEqual("gen-1", result.GenerationId);
        Assert.ContainsSingle(observed);
        Assert.AreEqual("opaque-id", observed[0].Case!.TestId);
        var captured = File.ReadAllText(argsPath);
        Assert.Contains(TestRunnerCli.RunCommand, captured, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("--framework", captured, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("--test", captured, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("discover", captured, StringComparison.OrdinalIgnoreCase);

        var stdin = File.ReadAllText(stdinPath);
        var execute = JsonSerializer.Deserialize(stdin, TestingJsonContext.Default.TestRunExecute);
        Assert.IsNotNull(execute);
        Assert.AreEqual(TestingProtocol.Sender, execute.Sender);
        Assert.AreEqual(runId, execute.Run.RunId);
        Assert.AreEqual(TestFrameworkId.NUnit, execute.Run.FrameworkId);
        Assert.AreEqual(TestSelectionKind.TestIds, execute.Run.Selection.Kind);
        Assert.AreEqual("Revit", execute.Host.HostName);
        Assert.AreEqual(60, execute.Host.PerTestTimeoutSeconds);
        Assert.DoesNotContain("runner_path", stdin, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Run_rethrows_the_sentence_the_runner_wrote_to_stderr()
    {
        const string sentence = "NUnit is older than what the adapter needs.";
        var directory = Path.Combine(Path.GetTempPath(), "DevTools", "TestingTransport", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var runnerPath = Path.Combine(directory, "fake-runner.cmd");
        File.WriteAllText(runnerPath, $"""
            @echo off
            echo {sentence} 1>&2
            exit /b 2
            """);

        using var client = new ProcessTestRunnerClient(runnerPath);
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => client.Run(
            new TestRunRequest(
                Guid.NewGuid(),
                TestFrameworkId.NUnit,
                new TestAssemblyReference(@"C:\tests\Sample.dll"),
                TestSelection.All),
            new TestHostOptions("Revit", "2025", false, 60, 180),
            _ => { }));

        Assert.AreEqual(sentence, error.Message);
    }

    [TestMethod]
    public void Missing_runtime_names_the_major()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DevTools", "TestingTransport", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var runnerPath = Path.Combine(directory, "fake-runner.cmd");
        File.WriteAllText(runnerPath, $"""
            @echo off
            echo You must install or update .NET to run this application. 1>&2
            exit /b {unchecked((int)0x80008096)}
            """);

        using var client = new ProcessTestRunnerClient(runnerPath);
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => client.Run(
            new TestRunRequest(
                Guid.NewGuid(),
                TestFrameworkId.NUnit,
                new TestAssemblyReference(@"C:\tests\Sample.dll"),
                TestSelection.All),
            new TestHostOptions("Revit", "2025", false, 60, 180),
            _ => { }));

        Assert.AreEqual($"RevitDevTool.TestAdapter needs the .NET {TestRunnerRuntime.Major} runtime or later.", error.Message);
    }

    [TestMethod]
    public void Cancel_before_the_runner_reads_stdin_reaches_the_runner()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DevTools", "TestingTransport", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var runId = Guid.NewGuid();
        var cancelled = new TestRunResponse(runId, TestFrameworkId.NUnit, "gen", [], true, null, null);
        var completed = cancelled with { Cancelled = false };
        File.WriteAllText(Path.Combine(directory, "cancelled.json"), JsonSerializer.Serialize(
            new TestRunnerStreamMessage(Response: cancelled), TestingJsonContext.Default.TestRunnerStreamMessage));
        File.WriteAllText(Path.Combine(directory, "completed.json"), JsonSerializer.Serialize(
            new TestRunnerStreamMessage(Response: completed), TestingJsonContext.Default.TestRunnerStreamMessage));
        var scriptPath = Path.Combine(directory, "runner.ps1");
        File.WriteAllText(scriptPath, $$"""
            Start-Sleep -Milliseconds 1500
            $signal = New-Object System.Threading.EventWaitHandle($false, [System.Threading.EventResetMode]::ManualReset, '{{TestCancelSignal.Name(runId)}}')
            $name = if ($signal.WaitOne(0)) { 'cancelled.json' } else { 'completed.json' }
            [Console]::OpenStandardInput().CopyTo([IO.Stream]::Null)
            Get-Content (Join-Path $PSScriptRoot $name)
            """);
        var runnerPath = Path.Combine(directory, "fake-runner.cmd");
        File.WriteAllText(runnerPath, $"""
            @echo off
            powershell -NoProfile -File "{scriptPath}"
            """);

        using var client = new ProcessTestRunnerClient(runnerPath);
        var run = Task.Run(() => client.Run(
            new TestRunRequest(runId, TestFrameworkId.NUnit, new TestAssemblyReference(@"C:\tests\Sample.dll"), TestSelection.All),
            new TestHostOptions("Revit", "2025", false, 60, 180),
            _ => { }));
        while (!run.IsCompleted)
        {
            client.Cancel(runId);
            Thread.Sleep(20);
        }

        Assert.IsTrue(run.GetAwaiter().GetResult().Cancelled);
    }

    [TestMethod]
    public void Cancel_after_dispose_does_not_throw()
    {
        var client = new ProcessTestRunnerClient(
            Path.Combine(Path.GetTempPath(), "missing-devtools-testrunner.exe"));
        client.Dispose();
        client.Cancel(Guid.NewGuid());
    }

    [TestMethod]
    public void ITestRunnerTransport_has_no_discover_method()
    {
        Assert.IsFalse(
            typeof(ITestRunnerTransport).GetMethods()
                .Any(static method => method.Name.Contains("Discover", StringComparison.OrdinalIgnoreCase)));
    }
}

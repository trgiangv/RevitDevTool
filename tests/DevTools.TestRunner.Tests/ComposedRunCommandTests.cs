using DevTools.Hosting;
using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Transport;
using DevTools.TestRunner.Debugging;
using DevTools.TestRunner.Parsing;
using DevTools.TestRunner.Services;
using System.IO.Pipes;
using System.Text.Json;

namespace DevTools.TestRunner.Tests;

[TestClass]
public sealed class ComposedRunCommandTests : RunnerTests
{
    [TestMethod]
    [ResourceLock(WellKnownResources.Console)]
    public async Task Run_sends_the_same_run_id_to_the_host()
    {
        await using var pipe = new FakeHostPipe();
        var hosts = new FakeTestSession(pipe.PipeName);
        var runId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var execute = Execute(runId, TestSelection.FromTestIds(["Sample.Fixture.PlainTest"]));

        var (exitCode, stdout, _) = await RunAsync(hosts, new FakeDebugger(), execute);

        Assert.AreEqual(0, exitCode);
        var request = await pipe.RunRequest.Task.WaitAsync(TestContext.CancellationToken);
        Assert.AreEqual(TestingProtocol.Run, request.Method);
        Assert.AreEqual(runId, request.RunId);
        Assert.Contains("Sample.Fixture.PlainTest", request.Filter, StringComparison.Ordinal);
        Assert.AreEqual(1, hosts.Calls);
        Assert.Contains("run_id", stdout, StringComparison.Ordinal);
    }

    [TestMethod]
    [ResourceLock(WellKnownResources.Console)]
    public async Task Events_are_written_in_order_before_the_response()
    {
        await using var pipe = new FakeHostPipe { Reply = HostReply.EventsThenResponse };

        var (exitCode, stdout, _) = await RunAsync(new FakeTestSession(pipe.PipeName), new FakeDebugger(), Execute(Guid.NewGuid()));

        Assert.AreEqual(0, exitCode);
        var lines = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonSerializer.Deserialize(line, TestingJsonContext.Default.TestRunnerStreamMessage)!)
            .ToList();
        Assert.AreSequenceEqual(
            [TestEventKinds.Started, "1", "2", "3", "response"],
            lines.Select(line => line.Response is null ? line.Event!.Message ?? line.Event.Kind : "response").ToArray());
    }

    [TestMethod]
    [ResourceLock(WellKnownResources.Console)]
    public async Task Host_that_never_starts_the_run_names_a_dialog()
    {
        await using var pipe = new FakeHostPipe { Reply = HostReply.Never };

        var (exitCode, _, stderr) = await RunAsync(new FakeTestSession(pipe.PipeName), new FakeDebugger(), Execute(Guid.NewGuid(), perTestTimeoutSeconds: 1));

        Assert.AreEqual(RunnerExitCode.RequestTimeout, exitCode);
        Assert.Contains("did not start the run within 1s", stderr, StringComparison.Ordinal);
        Assert.Contains("dialog", stderr, StringComparison.Ordinal);
    }

    [TestMethod]
    [ResourceLock(WellKnownResources.Console)]
    public async Task Host_silent_after_start_times_out_on_the_gap()
    {
        await using var pipe = new FakeHostPipe { Reply = HostReply.StartThenSilent };

        var (exitCode, _, stderr) = await RunAsync(new FakeTestSession(pipe.PipeName), new FakeDebugger(), Execute(Guid.NewGuid(), perTestTimeoutSeconds: 1));

        Assert.AreEqual(RunnerExitCode.RequestTimeout, exitCode);
        Assert.Contains("The host sent nothing for 1s.", stderr, StringComparison.Ordinal);
    }

    [TestMethod]
    [ResourceLock(WellKnownResources.Console)]
    public async Task Debug_parent_attaches_to_the_host_before_the_run()
    {
        await using var pipe = new FakeHostPipe();
        var debugger = new FakeDebugger();
        var execute = Execute(Guid.NewGuid());
        execute = execute with { Host = execute.Host with { DebugParentPid = Environment.ProcessId } };

        var (exitCode, _, _) = await RunAsync(new FakeTestSession(pipe.PipeName), debugger, execute);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual((1234, (int?)Environment.ProcessId), debugger.Attached);
    }

    [TestMethod]
    [ResourceLock(WellKnownResources.Console)]
    public async Task Unknown_host_and_unavailable_host_are_named()
    {
        var unknown = Execute(Guid.NewGuid());
        unknown = unknown with { Host = unknown.Host with { HostName = "UnknownHost" } };

        var (unknownExit, _, unknownError) = await RunAsync(new FakeTestSession("unused"), new FakeDebugger(), unknown);
        var (missingExit, _, missingError) = await RunAsync(new FakeTestSession(null), new FakeDebugger(), Execute(Guid.NewGuid()));

        Assert.AreEqual(RunnerExitCode.CliError, unknownExit);
        Assert.Contains("Unsupported host", unknownError, StringComparison.Ordinal);
        Assert.AreEqual(RunnerExitCode.NoHost, missingExit);
        Assert.Contains("pipe unavailable", missingError, StringComparison.Ordinal);
    }

    [TestMethod]
    [ResourceLock(WellKnownResources.Console)]
    public async Task Cancel_set_before_the_runner_starts_ends_the_run_without_a_request()
    {
        await using var pipe = new FakeHostPipe();
        var runId = Guid.NewGuid();
        using var adapterEvent = TestCancelSignal.Create(runId);
        adapterEvent.Set();

        var (exitCode, stdout, _) = await RunAsync(new FakeTestSession(pipe.PipeName), new FakeDebugger(), Execute(runId));

        Assert.AreNotEqual(0, exitCode);
        Assert.IsFalse(pipe.RunRequest.Task.IsCompleted);
        Assert.DoesNotContain("run_id", stdout, StringComparison.Ordinal);
    }

    private static TestRunExecute Execute(Guid runId, TestSelection? selection = null, int perTestTimeoutSeconds = 60) =>
        new(
            TestingProtocol.Sender,
            new TestHostOptions("Revit", "2026", false, perTestTimeoutSeconds, 180),
            new TestRunRequest(
                runId,
                TestFrameworkId.NUnit,
                new TestAssemblyReference(typeof(ComposedRunCommandTests).Assembly.Location),
                selection ?? TestSelection.All));

    private async Task<(int ExitCode, string Stdout, string Stderr)> RunAsync(
        ITestSession hosts,
        IDebuggerAttach debugger,
        TestRunExecute execute)
    {
        var json = JsonSerializer.Serialize(execute, TestingJsonContext.Default.TestRunExecute);
        var commands = new RunnerCommands(hosts, debugger, new BufferedRunInput(new StringReader(json)));
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        try
        {
            Console.SetOut(stdout);
            Console.SetError(stderr);
            var exitCode = await commands.Run(TestContext.CancellationToken);
            return (exitCode, stdout.ToString(), stderr.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
    }

    private sealed class FakeTestSession(string? pipeName) : ITestSession
    {
        public int Calls { get; private set; }

        public Task<TestHostPipe> EnsurePipeAsync(HostApp hostApp, string version, bool forceLaunch, int? hostPid, TimeSpan launchTimeout, CancellationToken cancellationToken = default)
        {
            Calls++;
            Assert.AreEqual(HostApp.Revit, hostApp);
            Assert.AreEqual("2026", version);
            Assert.IsFalse(forceLaunch);
            Assert.AreEqual(TimeSpan.FromSeconds(180), launchTimeout);
            return pipeName is null
                ? throw new InvalidOperationException("pipe unavailable")
                : Task.FromResult(new TestHostPipe(pipeName, 1234));
        }
    }

    private sealed class FakeDebugger : IDebuggerAttach
    {
        public (int HostPid, int? ParentPid)? Attached { get; private set; }

        public bool TryAttach(AttachTarget target, TextWriter warnings)
        {
            Attached = (target.HostProcessId, target.ParentProcessId);
            return true;
        }
    }

    private enum HostReply
    {
        Response,
        EventsThenResponse,
        StartThenSilent,
        Never,
    }

    private sealed record WireRequest(
        string Method,
        string Filter,
        Guid RunId);

    private sealed class FakeHostPipe : IAsyncDisposable
    {
        private readonly NamedPipeServerStream _pipe;
        private readonly CancellationTokenSource _cancellation = new();
        private readonly Task _serving;

        public FakeHostPipe()
        {
            PipeName = $"devtools-task5-{Guid.NewGuid():N}";
            _pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            _serving = ServeAsync();
        }

        public string PipeName { get; }
        public HostReply Reply { get; init; }
        public TaskCompletionSource<WireRequest> RunRequest { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private async Task ServeAsync()
        {
            try
            {
                await _pipe.WaitForConnectionAsync(_cancellation.Token);
                using var connection = new BridgePipeConnection(_pipe);
                connection.MessageReceived += message => _ = RespondAsync(connection, message);
                connection.StartReadLoop();
                await Task.Delay(Timeout.InfiniteTimeSpan, _cancellation.Token);
            }
            catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
            {
            }
        }

        private async Task RespondAsync(BridgePipeConnection connection, BridgeMessage request)
        {
            if (request.Type != BridgeMessage.TypeRequest || request.Id is null)
                return;

            if (request.Method == TestingProtocol.Hello)
            {
                await connection.WriteAsync(BridgeMessage.Response(
                    request.Id,
                    JsonSerializer.SerializeToElement(
                        new TestHelloResponse(TestFrameworkId.NUnit, "Revit", "2026", 1234, false, TestingProtocol.Sender),
                        TestingJsonContext.Default.TestHelloResponse)), _cancellation.Token);
                return;
            }

            if (request.Method != TestingProtocol.Run)
                return;

            var run = request.Params!.Value.Deserialize(TestingJsonContext.Default.TestRunRequest)!;
            RunRequest.TrySetResult(new WireRequest(
                request.Method,
                string.Join(",", run.Selection.TestIds.Concat(
                    string.IsNullOrWhiteSpace(run.Selection.FilterData)
                        ? []
                        : [run.Selection.FilterData])),
                run.RunId));
            if (Reply == HostReply.Never)
                return;

            if (Reply is HostReply.EventsThenResponse or HostReply.StartThenSilent)
                await NotifyAsync(connection, run.RunId, TestEventKinds.Started, null);
            if (Reply == HostReply.StartThenSilent)
                return;

            if (Reply == HostReply.EventsThenResponse)
            {
                foreach (var text in new[] { "1", "2", "3" })
                    await NotifyAsync(connection, run.RunId, TestEventKinds.Output, text);
            }

            await connection.WriteAsync(BridgeMessage.Response(
                request.Id,
                JsonSerializer.SerializeToElement(
                    new TestRunResponse(run.RunId, TestFrameworkId.NUnit, "generation", [], false, null, null),
                    TestingJsonContext.Default.TestRunResponse)), _cancellation.Token);
        }

        private Task NotifyAsync(BridgePipeConnection connection, Guid runId, string kind, string? message) =>
            connection.WriteAsync(
                BridgeMessage.Notification(
                    TestingProtocol.Progress,
                    JsonSerializer.SerializeToElement(
                        new TestEvent(runId, kind, null, message, null),
                        TestingJsonContext.Default.TestEvent)),
                _cancellation.Token);

        public async ValueTask DisposeAsync()
        {
            await _cancellation.CancelAsync();
            await _pipe.DisposeAsync();
            try { await _serving; } catch (ObjectDisposedException) { }
            _cancellation.Dispose();
        }
    }
}

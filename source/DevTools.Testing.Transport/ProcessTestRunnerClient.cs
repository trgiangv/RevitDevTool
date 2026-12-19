using DevTools.Testing.Abstractions.Contracts;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace DevTools.Testing.Transport;

public sealed class ProcessTestRunnerClient : ITestRunnerTransport
{
    private readonly string _runnerPath;
    private readonly Lock _processLock = new();
    private Process? _activeProcess;
    private Guid? _activeRunId;
    private EventWaitHandle? _cancelEvent;

    public ProcessTestRunnerClient(string runnerPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runnerPath);
        _runnerPath = runnerPath;
    }

    public TestRunResponse Run(
        TestRunRequest request,
        TestHostOptions hostOptions,
        Action<TestEvent> onEvent)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(hostOptions);
        ArgumentNullException.ThrowIfNull(onEvent);

        var json = TestRunnerCli.SerializeExecute(request, hostOptions);
        return RunProcess(hostOptions, json, request.RunId, onEvent);
    }

    public void Cancel(Guid runId)
    {
        // Signal only. The in-flight Run WaitForExit collects the process.
        lock (_processLock)
        {
            if (_activeRunId == runId)
                _cancelEvent?.Set();
        }
    }

    public void Dispose()
    {
        Process? process;
        lock (_processLock)
        {
            process = _activeProcess;
            _cancelEvent?.Set();
            _activeProcess = null;
            _activeRunId = null;
        }

        try
        {
            if (process is { HasExited: false })
                process.WaitForExit(TestHostTiming.CancelDetachWaitMilliseconds);
        }
        catch (InvalidOperationException)
        {
            // Process already exited.
        }

        TryTerminate(process, waitForExit: false);
    }

    private TestRunResponse RunProcess(
        TestHostOptions hostOptions,
        string stdin,
        Guid runId,
        Action<TestEvent> onEvent)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = _runnerPath,
            Arguments = TestRunnerCli.RunCommand,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using var cancelEvent = TestCancelSignal.Create(runId);
        lock (_processLock)
        {
            _cancelEvent = cancelEvent;
            _activeRunId = runId;
        }

        using var process = new Process();
        try
        {
            process.StartInfo = startInfo;
            if (!process.Start())
                throw new InvalidOperationException("Could not start the DevTools TestRunner process.");

            lock (_processLock)
                _activeProcess = process;

            return ReadProcessResult(process, hostOptions, stdin, runId, onEvent);
        }
        finally
        {
            ClearActive(cancelEvent);
        }
    }

    private static TestRunResponse ReadProcessResult(
        Process process,
        TestHostOptions hostOptions,
        string stdin,
        Guid runId,
        Action<TestEvent> onEvent)
    {
        var parsed = new RunnerOutputState();
        var stdoutTask = Task.Run(() => DrainStdout(process, onEvent, parsed));
        var stderrTask = process.StandardError.ReadToEndAsync();
        WriteStdin(process, stdin);
        WaitForRunnerExit(process, hostOptions, parsed, stdoutTask, stderrTask);
        DrainOutput(stdoutTask, stderrTask);
        var response = RequireResponse(parsed, process, stderrTask.Result, onEvent);
        EnsureSameRun(response, runId);
        ReplayResponseCasesIfNoEvents(parsed, onEvent);
        return response;
    }

    private static void DrainStdout(Process process, Action<TestEvent> onEvent, RunnerOutputState parsed)
    {
        while (process.StandardOutput.ReadLine() is { } line)
        {
            Volatile.Write(ref parsed.LastLine, Stopwatch.GetTimestamp());
            parsed.Buffer.AppendLine(line);
            ConsumeStdoutLine(line, onEvent, parsed);
        }
    }

    private static void WriteStdin(Process process, string stdin)
    {
        var stdinBytes = Encoding.UTF8.GetBytes(stdin);
        try
        {
            process.StandardInput.BaseStream.Write(stdinBytes, 0, stdinBytes.Length);
            process.StandardInput.BaseStream.Flush();
            process.StandardInput.Close();
        }
        catch (IOException)
        {
        }
    }

    /// <summary>
    /// Waits while the runner keeps writing: the budget is the longest allowed gap
    /// between stdout lines, not a total.
    /// </summary>
    private static void WaitForRunnerExit(
        Process process,
        TestHostOptions hostOptions,
        RunnerOutputState parsed,
        Task stdoutTask,
        Task<string> stderrTask)
    {
        var timeoutMs = TestHostTiming.ComputeAdapterRunnerProcessTimeoutSeconds(
            hostOptions.LaunchTimeoutSeconds,
            hostOptions.PerTestTimeoutSeconds) * 1000L;
        while (true)
        {
            var idleMs = (Stopwatch.GetTimestamp() - Volatile.Read(ref parsed.LastLine)) * 1000 / Stopwatch.Frequency;
            var remainingMs = timeoutMs - idleMs;
            if (remainingMs <= 0)
                break;
            if (process.WaitForExit((int)Math.Min(remainingMs, int.MaxValue)))
                return;
        }

        try
        {
            TryTerminate(process, waitForExit: false);
        }
        catch
        {
            // Best effort.
        }

        Task.WaitAll([stdoutTask, stderrTask], TestHostTiming.TimedOutProcessOutputDrainMilliseconds);
        var stderr = stderrTask.IsCompleted ? stderrTask.Result : string.Empty;
        var detail = string.IsNullOrWhiteSpace(stderr) ? string.Empty : $"{Environment.NewLine}{stderr.Trim()}";
        throw new TimeoutException(
            $"The DevTools TestRunner process did not finish within {timeoutMs / 1000}s.{detail}");
    }

    private static void DrainOutput(Task stdoutTask, Task stderrTask)
    {
        if (!Task.WaitAll([stdoutTask, stderrTask], TestHostTiming.ExitedProcessOutputDrainMilliseconds))
            throw new TimeoutException("Timed out reading TestRunner output.");
    }

    private static TestRunResponse RequireResponse(
        RunnerOutputState parsed,
        Process process,
        string stderrOutput,
        Action<TestEvent> onEvent)
    {
        if (parsed.Response is null)
            ConsumeStdoutLine(parsed.Buffer.ToString(), onEvent, parsed);

        if (parsed.Response is not null)
            return parsed.Response;

        throw new InvalidOperationException(DescribeFailure(process.ExitCode, stderrOutput));
    }

    private static string DescribeFailure(int exitCode, string stderrOutput)
    {
        if (exitCode is FrameworkMissingFailure or CoreHostLibMissingFailure)
            return $"RevitDevTool.TestAdapter needs the .NET {TestRunnerRuntime.Major} runtime or later.";

        return string.IsNullOrWhiteSpace(stderrOutput)
            ? $"TestRunner process exited with code {exitCode}."
            : stderrOutput.Trim();
    }

    private const int FrameworkMissingFailure = unchecked((int)0x80008096);
    private const int CoreHostLibMissingFailure = unchecked((int)0x80008083);

    private static void EnsureSameRun(TestRunResponse response, Guid runId)
    {
        if (response.RunId == runId)
            return;

        throw new InvalidOperationException(
            $"TestRunner returned RunId '{response.RunId}' but the adapter sent '{runId}'.");
    }

    private static void ReplayResponseCasesIfNoEvents(RunnerOutputState parsed, Action<TestEvent> onEvent)
    {
        if (parsed.SawEvent || parsed.Response is null)
            return;

        foreach (var result in parsed.Response.Results)
        {
            onEvent(new TestEvent(
                parsed.Response.RunId,
                TestEventKinds.Case,
                result,
                null,
                null));
        }
    }

    private sealed class RunnerOutputState
    {
        public TestRunResponse? Response;
        public bool SawEvent;
        public long LastLine = Stopwatch.GetTimestamp();
        public StringBuilder Buffer { get; } = new();
    }

    private static void ConsumeStdoutLine(
        string line,
        Action<TestEvent> onEvent,
        RunnerOutputState state)
    {
        if (string.IsNullOrWhiteSpace(line))
            return;

        if (!TryReadStreamMessage(line, out var message) || message is null)
            return;

        if (message.Event is { Kind: not TestEventKinds.Started } testingEvent)
        {
            state.SawEvent = true;
            onEvent(testingEvent);
        }

        if (message.Response is { } streamed)
            state.Response = streamed;
    }

    private static bool TryReadStreamMessage(string json, out TestRunnerStreamMessage? message)
    {
        message = null;
        try
        {
            message = JsonSerializer.Deserialize(json, TestingJsonContext.Default.TestRunnerStreamMessage);
            return message is { Event: not null } or { Response: not null };
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private void ClearActive(EventWaitHandle cancelEvent)
    {
        lock (_processLock)
        {
            if (!ReferenceEquals(_cancelEvent, cancelEvent)) return;
            _cancelEvent = null;
            _activeProcess = null;
            _activeRunId = null;
        }
    }

    private static void TryTerminate(Process? process, bool waitForExit)
    {
        try
        {
            if (process is not { HasExited: false })
                return;

            if (waitForExit && process.WaitForExit(2_000))
                return;

            process.Kill();
        }
        catch (ObjectDisposedException)
        {
            // Process was never started or already disposed.
        }
        catch (InvalidOperationException)
        {
            // Process exited between the state check and the operation.
        }
    }
}

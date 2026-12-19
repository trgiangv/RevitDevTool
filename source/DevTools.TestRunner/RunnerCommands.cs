using ConsoleAppFramework;
using DevTools.Hosting;
using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Transport;
using DevTools.TestRunner.Debugging;
using DevTools.TestRunner.Parsing;
using DevTools.TestRunner.Services;
using System.Text.Json;

namespace DevTools.TestRunner;

public sealed class RunnerCommands(
    ITestSession session,
    IDebuggerAttach debugger,
    IRunInput runInput)
{
    private static readonly Lock StdoutGate = new();

    /// <summary>
    /// Adapter → Runner entry. Stdin is one <see cref="TestRunExecute"/>
    /// JSON document; <see cref="TestRunRequest.RunId"/> is preserved to the host.
    /// </summary>
    [Command("run")]
    public async Task<int> Run(CancellationToken cancellationToken = default)
    {
        var json = await runInput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);

        TestRunExecute? execute;
        try
        {
            execute = JsonSerializer.Deserialize(json, TestingJsonContext.Default.TestRunExecute);
        }
        catch (JsonException exception)
        {
            await Console.Error.WriteLineAsync($"Invalid run JSON: {exception.Message}").ConfigureAwait(false);
            return RunnerExitCode.CliError;
        }

        if (execute is null)
        {
            await Console.Error.WriteLineAsync("run stdin was empty.").ConfigureAwait(false);
            return RunnerExitCode.CliError;
        }

        if (TestingProtocol.Mismatch(execute) is { } mismatch)
        {
            WriteStream(new TestRunnerStreamMessage(Response: Incompatible(execute.Run, mismatch)));
            await Console.Error.WriteLineAsync(mismatch).ConfigureAwait(false);
            return RunnerExitCode.CliError;
        }

        if (!File.Exists(execute.Run.Assembly.Path))
        {
            await Console.Error.WriteLineAsync($"Assembly not found: {execute.Run.Assembly.Path}")
                .ConfigureAwait(false);
            return RunnerExitCode.CliError;
        }

        if (Invalid(execute.Host) is { } error)
        {
            await Console.Error.WriteLineAsync(error).ConfigureAwait(false);
            return RunnerExitCode.CliError;
        }

        var host = execute.Host with { HostName = execute.Host.HostName.Trim(), HostVersion = execute.Host.HostVersion.Trim() };
        return await Execute(execute with { Host = host }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> Execute(TestRunExecute execute, CancellationToken cancellationToken)
    {
        using var cancelSignal = TestCancelSignal.Create(execute.Run.RunId);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var stopCancelMonitor = new CancellationTokenSource();
        if (cancelSignal.WaitOne(0))
            linked.Cancel();

        var cancelMonitor = MonitorCancelSignalAsync(cancelSignal, linked, stopCancelMonitor.Token);
        try
        {
            return await ExecuteOnHost(execute, linked.Token).ConfigureAwait(false);
        }
        finally
        {
            await stopCancelMonitor.CancelAsync().ConfigureAwait(false);
            await cancelMonitor.ConfigureAwait(false);
        }
    }

    private async Task<int> ExecuteOnHost(TestRunExecute execute, CancellationToken cancellationToken)
    {
        var host = execute.Host;
        if (!Enum.TryParse(host.HostName, ignoreCase: true, out HostApp hostApp))
            return await Fail(RunnerExitCode.CliError, $"Unsupported host '{host.HostName}'.").ConfigureAwait(false);

        TestHostPipe pipe;
        try
        {
            pipe = await session.EnsurePipeAsync(
                    hostApp,
                    host.HostVersion,
                    host.ForceLaunch,
                    host.HostPid,
                    TimeSpan.FromSeconds(host.LaunchTimeoutSeconds),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            return await Fail(RunnerExitCode.NoHost, exception.Message).ConfigureAwait(false);
        }

        if (host.DebugParentPid is > 0)
            debugger.TryAttach(new AttachTarget(pipe.ProcessId, host.DebugParentPid), Console.Error);

        var budget = TimeSpan.FromSeconds(host.PerTestTimeoutSeconds);
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        idle.CancelAfter(budget);
        var started = false;
        try
        {
            await using var client = await TestPipeClient.ConnectAsync(
                    pipe.PipeName,
                    TimeSpan.FromSeconds(TestHostTiming.HostPipeConnectTimeoutSeconds),
                    idle.Token)
                .ConfigureAwait(false);
            var hello = await client.HelloAsync(execute.Run.FrameworkId, idle.Token).ConfigureAwait(false);
            EnsureHelloMatches(hello, execute);
            idle.CancelAfter(budget);
            var response = await client.RunAsync(
                    execute.Run,
                    testingEvent =>
                    {
                        Volatile.Write(ref started, true);
                        idle.CancelAfter(budget);
                        WriteStream(new TestRunnerStreamMessage(Event: testingEvent));
                    },
                    idle.Token)
                .ConfigureAwait(false);
            return Complete(response);
        }
        catch (HostIncompatibleException stop)
        {
            return Complete(Incompatible(execute.Run, stop.Message));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return await Fail(
                    RunnerExitCode.RequestTimeout,
                    Volatile.Read(ref started)
                        ? $"The host sent nothing for {host.PerTestTimeoutSeconds}s."
                        : $"The host did not start the run within {host.PerTestTimeoutSeconds}s; a dialog open in the host is the likely cause.")
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            return await Fail(RunnerExitCode.NoHost, exception.Message).ConfigureAwait(false);
        }
    }

    private static int Complete(TestRunResponse response)
    {
        WriteStream(new TestRunnerStreamMessage(Response: response));
        return HasRunFailure(response) ? RunnerExitCode.TestFailure : RunnerExitCode.Ok;
    }

    private static async Task<int> Fail(int exitCode, string error)
    {
        await Console.Error.WriteLineAsync(error).ConfigureAwait(false);
        return exitCode;
    }

    internal static string? Invalid(TestHostOptions host)
    {
        if (string.IsNullOrWhiteSpace(host.HostName))
            return "Host name is required.";
        if (string.IsNullOrWhiteSpace(host.HostVersion))
            return "Host version is required.";
        if (host.DebugParentPid is <= 0)
            return "Debug parent pid requires a positive process id.";
        if (host.HostPid is <= 0)
            return "Host pid requires a positive process id.";
        if (host.HostPid is not null && host.ForceLaunch)
            return "Host pid selects a running host and cannot be combined with ForceLaunch.";
        if (host.PerTestTimeoutSeconds <= 0)
            return "Per-test timeout must be positive.";
        if (host.LaunchTimeoutSeconds <= 0)
            return "Launch timeout must be positive.";
        return null;
    }

    private static TestRunResponse Incompatible(TestRunRequest run, string sentence) =>
        new(
            run.RunId,
            run.FrameworkId,
            string.Empty,
            [],
            false,
            TestingProtocol.IncompatibleCode,
            sentence);

    private static void WriteStream(TestRunnerStreamMessage message)
    {
        var line = JsonSerializer.Serialize(message, TestingJsonContext.Default.TestRunnerStreamMessage);
        lock (StdoutGate)
            Console.WriteLine(line);
    }

    private static async Task MonitorCancelSignalAsync(
        EventWaitHandle cancelSignal,
        CancellationTokenSource linked,
        CancellationToken stopMonitoring)
    {
        var signaled = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = ThreadPool.RegisterWaitForSingleObject(
            cancelSignal,
            static (state, _) => ((TaskCompletionSource)state!).TrySetResult(),
            signaled,
            Timeout.InfiniteTimeSpan,
            executeOnlyOnce: true);

        try
        {
            await signaled.Task.WaitAsync(stopMonitoring).ConfigureAwait(false);
            await linked.CancelAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stopMonitoring.IsCancellationRequested)
        {
        }
        finally
        {
            registration.Unregister(null);
        }
    }

    internal static void EnsureHelloMatches(TestHelloResponse hello, TestRunExecute execute)
    {
        if (TestingProtocol.RuntimeMismatch(hello, execute.Run.Assembly.Path, execute.Run.FrameworkId) is { } mismatch)
            throw new HostIncompatibleException(mismatch);

        if (hello.FrameworkId != execute.Run.FrameworkId)
        {
            throw new InvalidOperationException(
                $"Host framework '{hello.FrameworkId}' does not match '{execute.Run.FrameworkId}'.");
        }

        if (!string.Equals(hello.Host, execute.Host.HostName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Host '{hello.Host}' does not match requested '{execute.Host.HostName}'.");
        }

        if (!string.Equals(hello.HostVersion, execute.Host.HostVersion, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Host version '{hello.HostVersion}' does not match requested '{execute.Host.HostVersion}'.");
        }

        if (hello.IsBusy)
            throw new InvalidOperationException(TestingProtocol.BusyMessage);
    }

    private static bool HasRunFailure(TestRunResponse response)
    {
        if (!string.IsNullOrWhiteSpace(response.DiagnosticCode))
            return true;

        if (response.Cancelled)
            return true;

        return response.Results.Any(result =>
            string.Equals(result.Outcome, TestOutcomes.Failed, StringComparison.Ordinal)
            || string.Equals(result.Outcome, TestOutcomes.Error, StringComparison.Ordinal)
            || string.Equals(result.Outcome, TestOutcomes.Cancelled, StringComparison.Ordinal));
    }
}

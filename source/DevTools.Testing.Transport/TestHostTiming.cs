namespace DevTools.Testing.Transport;

/// <summary>
/// Adapter-side budgets around the TestRunner child process.
/// Host-facing timeouts are MSBuild properties on the consumer test project
/// (<c>PerTestTimeout</c>, <c>LaunchTimeout</c>) and arrive here as
/// <c>TestHostOptions</c>. The constants below are local I/O slack
/// and are not csproj options.
/// </summary>
public static class TestHostTiming
{
    /// <summary>
    /// After Test Explorer Cancel, wait for TestRunner to Detach the host
    /// before killing the process.
    /// </summary>
    public const int CancelDetachWaitMilliseconds = 5_000;

    /// <summary>Named-pipe connect timeout before a request.</summary>
    public const int HostPipeConnectTimeoutSeconds = 30;

    /// <summary>
    /// Extra seconds on the adapter's wait for the TestRunner. The TestRunner may still be
    /// flushing JSON after its own host wait has already ended.
    /// </summary>
    public const int RunnerProcessTimeoutSlackSeconds = 30;

    /// <summary>
    /// Drain redirected stdout/stderr after killing a timed-out TestRunner.
    /// </summary>
    public const int TimedOutProcessOutputDrainMilliseconds = 5_000;

    /// <summary>
    /// Finish reading redirected streams after TestRunner has already exited.
    /// </summary>
    public const int ExitedProcessOutputDrainMilliseconds = 30_000;

    /// <summary>
    /// The longest the adapter waits for the TestRunner without a line on its stdout.
    /// Always includes launch timeout: <c>ForceLaunch=true</c> starts a host, and
    /// <c>ForceLaunch=false</c> still cold-starts when no matching pipe exists.
    /// </summary>
    public static int ComputeAdapterRunnerProcessTimeoutSeconds(
        int launchTimeoutSeconds,
        int perTestTimeoutSeconds) =>
        launchTimeoutSeconds + perTestTimeoutSeconds + RunnerProcessTimeoutSlackSeconds;
}

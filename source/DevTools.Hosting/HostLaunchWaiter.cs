using System.Diagnostics;

namespace DevTools.Hosting;

public enum HostStatus
{
    Ready,
    Exited,
    TimedOut,
    Cancelled
}

/// <summary>
/// Single wait loop for launched host processes. Ready probes stay at the caller.
/// </summary>
public static class HostLaunchWaiter
{
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromMilliseconds(500);

    public static async Task<HostStatus> UntilAsync(
        Process process,
        Func<bool> isReady,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        TimeSpan? pollInterval = null,
        Task? wake = null)
    {
        var poll = pollInterval ?? DefaultPollInterval;
        var clock = Stopwatch.StartNew();

        while (true)
        {
            var remaining = timeout - clock.Elapsed;
            if (CompletedStatus(process, isReady, remaining, cancellationToken) is { } status)
                return status;

            if (!await TryWaitAsync(remaining, poll, wake, cancellationToken).ConfigureAwait(false))
                return HostStatus.Cancelled;
        }
    }

    private static HostStatus? CompletedStatus(
        Process process,
        Func<bool> isReady,
        TimeSpan remaining,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return HostStatus.Cancelled;
        if (process.HasExited)
            return HostStatus.Exited;
        if (isReady())
            return HostStatus.Ready;
        if (remaining <= TimeSpan.Zero)
            return HostStatus.TimedOut;
        return null;
    }

    private static async Task<bool> TryWaitAsync(
        TimeSpan remaining,
        TimeSpan poll,
        Task? wake,
        CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var sleep = Task.Delay(remaining < poll ? remaining : poll, stop.Token);
        await Task.WhenAny(sleep, wake ?? sleep).ConfigureAwait(false);
        stop.Cancel();
        return !cancellationToken.IsCancellationRequested;
    }

    /// <summary>
    /// The caller spawned this process. Cancel and timeout must not leave it booting.
    /// Ready keeps the process for reuse; Exited is already gone.
    /// </summary>
    public static void TerminateIfIncomplete(Process process, HostStatus status)
    {
        if (status is HostStatus.Ready or HostStatus.Exited)
            return;

        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // The process can exit between HasExited and Kill.
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Termination is best effort; the caller receives the original timeout/cancel status.
        }
    }
}

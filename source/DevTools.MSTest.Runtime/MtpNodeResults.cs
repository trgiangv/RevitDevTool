using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Runtime;
using Microsoft.Testing.Platform.Extensions.Messages;

namespace DevTools.Testing.Mtp;

/// <summary>
/// MTP <see cref="TestNode"/> to <see cref="TestCaseResult"/> core shared by the
/// MSTest and TUnit runtimes (owned by DevTools.MSTest.Runtime, linked into
/// DevTools.TUnit.Runtime). Framework-specific output capture and full names
/// stay in each runtime.
/// </summary>
internal static class MtpNodeResults
{
    /// <summary>MTP 2.x only; MTP 3 removed the type, so it is matched by name.</summary>
    private const string CancelledStateTypeName =
        "Microsoft.Testing.Platform.Extensions.Messages.CancelledTestNodeStateProperty";

    /// <summary>A failed attempt that <c>[Retry]</c> runs again is not the end of its test.</summary>
    public static bool HasTerminalState(TestNode node)
    {
        var properties = node.Properties;
        if (properties.SingleOrDefault<RetryAttemptProperty>()?.IsSuperseded == true)
            return false;

        return properties.SingleOrDefault<SkippedTestNodeStateProperty>() is not null
            || properties.SingleOrDefault<FailedTestNodeStateProperty>() is not null
            || properties.SingleOrDefault<ErrorTestNodeStateProperty>() is not null
            || properties.SingleOrDefault<TimeoutTestNodeStateProperty>() is not null
            || CancelledState(properties) is not null
            || properties.SingleOrDefault<PassedTestNodeStateProperty>() is not null;
    }

    public static string? FrameworkOutput(TestNode node)
    {
        var stdout = node.Properties.SingleOrDefault<StandardOutputProperty>()?.StandardOutput;
        var stderr = node.Properties.SingleOrDefault<StandardErrorProperty>()?.StandardError;
        if (string.IsNullOrWhiteSpace(stdout))
            return string.IsNullOrWhiteSpace(stderr) ? null : stderr;
        return string.IsNullOrWhiteSpace(stderr) ? stdout : stdout + Environment.NewLine + stderr;
    }

    /// <summary>
    /// Maps a node in a terminal state. A node still in progress when the run was
    /// cancelled counts as cancelled; any other non-terminal node maps to null.
    /// <c>FullName</c> is the MTP uid; callers replace it when they know better.
    /// </summary>
    public static TestCaseResult? Map(TestNode node, bool runCancelled)
    {
        var properties = node.Properties;
        var skipped = properties.SingleOrDefault<SkippedTestNodeStateProperty>();
        var failed = properties.SingleOrDefault<FailedTestNodeStateProperty>();
        var error = properties.SingleOrDefault<ErrorTestNodeStateProperty>();
        var timeout = properties.SingleOrDefault<TimeoutTestNodeStateProperty>();
        var cancelled = CancelledState(properties);
        var terminal = HasTerminalState(node);
        var abandoned = !terminal
            && runCancelled
            && properties.SingleOrDefault<InProgressTestNodeStateProperty>() is not null;
        if (!terminal && !abandoned)
            return null;

        var outcome = GetOutcome(skipped, failed, error, timeout, cancelled, abandoned);
        var exception = failed?.Exception ?? error?.Exception ?? timeout?.Exception ?? ExceptionOf(cancelled);
        var message = skipped?.Explanation
            ?? failed?.Explanation
            ?? error?.Explanation
            ?? timeout?.Explanation
            ?? cancelled?.Explanation
            ?? exception?.Message;
        var timing = properties.SingleOrDefault<TimingProperty>();
        var location = properties.SingleOrDefault<TestFileLocationProperty>();
        var output = FrameworkOutput(node);
        var testId = node.Uid.Value;
        return new TestCaseResult(
            testId,
            node.DisplayName,
            outcome,
            timing?.GlobalTiming.Duration.TotalMilliseconds ?? 0,
            message,
            exception?.StackTrace,
            string.IsNullOrWhiteSpace(output) ? null : output,
            location is null
                ? null
                : new TestSourceLocation(location.FilePath, location.LineSpan.Start.Line),
            [],
            [],
            FullName: testId,
            SkipReason: skipped?.Explanation);
    }

    private static TestNodeStateProperty? CancelledState(PropertyBag properties)
    {
        var state = properties.SingleOrDefault<TestNodeStateProperty>();
        return state?.GetType().FullName == CancelledStateTypeName ? state : null;
    }

    private static Exception? ExceptionOf(TestNodeStateProperty? state) =>
        state is null
            ? null
            : InternalMembers.Property(state.GetType(), "Exception").GetValue(state) as Exception;

    private static string GetOutcome(
        SkippedTestNodeStateProperty? skipped,
        FailedTestNodeStateProperty? failed,
        ErrorTestNodeStateProperty? error,
        TimeoutTestNodeStateProperty? timeout,
        TestNodeStateProperty? cancelled,
        bool abandoned)
    {
        if (cancelled is not null || abandoned)
            return TestOutcomes.Cancelled;
        if (skipped is not null)
            return TestOutcomes.Skipped;
        if (error is not null)
            return TestOutcomes.Error;
        if (failed is not null || timeout is not null)
            return TestOutcomes.Failed;
        return TestOutcomes.Passed;
    }
}

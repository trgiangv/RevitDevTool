using DevTools.Testing.Abstractions.Contracts;

namespace DevTools.Testing.Abstractions.Runtime;

public interface ITestEventSink
{
    void Publish(TestEvent testingEvent);
}

/// <summary>
/// The host API thread, one turn at a time. The thread returns to the host between two turns.
/// </summary>
public interface IHostTurns
{
    /// <summary>Why the thread cannot go back to the host now, or null. Read on the host thread.</summary>
    string? Refusal { get; }

    /// <summary>
    /// Runs <paramref name="turn"/> in a later turn, never inside the current one. The task
    /// completes when the turn is over and faults when the host cannot run it.
    /// </summary>
    Task NextAsync(Action turn);
}

public interface ITestingRuntimeSession : IDisposable
{
    string GenerationId { get; }

    /// <summary>
    /// Starts the run on the calling host thread. The call returns when the run is over or when
    /// a test waits in an <c>await</c>; the run then goes on in turns from <paramref name="turns"/>.
    /// </summary>
    Task<TestRunResponse> RunAsync(
        TestRunRequest request,
        ITestEventSink eventSink,
        IHostTurns turns,
        CancellationToken cancellationToken);
}

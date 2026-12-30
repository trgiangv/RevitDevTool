using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Runtime;
using System.Collections.Concurrent;

namespace DevTools.Testing.Shared;

/// <summary>Host turns on the thread that calls <see cref="Complete{T}"/>.</summary>
internal sealed class QueuedTurns : IHostTurns
{
    private readonly BlockingCollection<(Action Turn, TaskCompletionSource<bool> Done)> _turns = [];

    public string? Refusal { get; set; }

    public int Count { get; private set; }

    public Task NextAsync(Action turn)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _turns.Add((turn, done));
        return done.Task;
    }

    public T Complete<T>(Task<T> run)
    {
        run.ContinueWith(_ => _turns.CompleteAdding(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        foreach (var (turn, done) in _turns.GetConsumingEnumerable())
        {
            Count++;
            turn();
            done.SetResult(true);
        }

        return run.GetAwaiter().GetResult();
    }
}

internal static class SessionRuns
{
    public static TestRunResponse Run(
        this ITestingRuntimeSession session,
        TestRunRequest request,
        ITestEventSink eventSink,
        CancellationToken cancellationToken)
    {
        var turns = new QueuedTurns();
        return turns.Complete(session.RunAsync(request, eventSink, turns, cancellationToken));
    }
}

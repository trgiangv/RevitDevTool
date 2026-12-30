using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Runtime;
using DevTools.Testing.Host.Runtime;

namespace DevTools.Testing.Host.Tests;

internal static class ManagerRuns
{
    public static TestRunResponse Run(
        this TestingRuntimeSessionManager manager,
        TestRunRequest request,
        ITestEventSink eventSink,
        CancellationToken cancellationToken = default)
    {
        var turns = new QueuedTurns();
        return turns.Complete(manager.RunAsync(request, eventSink, turns, cancellationToken));
    }
}

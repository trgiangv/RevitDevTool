using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Runtime;

namespace DevTools.Testing.Abstractions.Providers;

public interface ITestFrameworkProvider
{
    TestFrameworkId FrameworkId { get; }

    Task<TestRunResponse> RunAsync(
        TestRunRequest request,
        ITestEventSink eventSink,
        IHostTurns turns,
        CancellationToken cancellationToken);
}

using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Runtime;
using System.Reflection;

namespace DevTools.TUnit.Runtime;

public sealed class TUnitRuntimeSession : CancellableRuntimeSession
{
    private readonly Assembly _testAssembly;

    public TUnitRuntimeSession(Assembly testAssembly, string assemblyPath, string generationId)
        : base("TUnit", assemblyPath, generationId)
    {
        ArgumentNullException.ThrowIfNull(testAssembly);
        _testAssembly = testAssembly;
    }

    protected override async Task<TestRunResponse> ExecuteAsync(
        TestRunRequest request,
        ITestEventSink eventSink,
        IHostTurns turns,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return CreateCancelledResponse(request);

        if (request.Selection.Kind is TestSelectionKind.FrameworkFilter or TestSelectionKind.Names)
            return CreateInvalidSelectionResponse(request, "TUnit runs All or TestIds. The testhost run mapper resolves Names.");

        var published = new HashSet<string>(StringComparer.Ordinal);
        var results = await TUnitEngineHost.RunAsync(_testAssembly, request.Selection, turns, Publish, cancellationToken).ConfigureAwait(false);
        PublishResults(request.RunId, results.Where(result => !published.Contains(result.TestId)).ToList(), eventSink);

        return CreateCompletedResponse(
            request,
            results,
            cancellationToken.IsCancellationRequested
                || results.Any(result => result.Outcome == TestOutcomes.Cancelled));

        void Publish(IReadOnlyList<TestCaseResult> ended)
        {
            published.UnionWith(ended.Select(result => result.TestId));
            PublishResults(request.RunId, ended, eventSink);
        }
    }
}

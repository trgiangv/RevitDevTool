using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Runtime;
using NUnit.Framework.Api;
using System.Reflection;

namespace DevTools.NUnit.Runtime;

public sealed class NUnitRuntimeSession : CancellableRuntimeSession
{

    private readonly Assembly _testAssembly;
    private readonly NUnitLocationProvider _locationProvider;
    private readonly NUnitTestAssemblyRunner _runner;

    private bool _loaded;

    public NUnitRuntimeSession(
        Assembly testAssembly,
        string assemblyPath,
        string generationId)
        : base("NUnit", assemblyPath, generationId)
    {
        ArgumentNullException.ThrowIfNull(testAssembly);
        _testAssembly = testAssembly;

        _locationProvider = new NUnitLocationProvider(AssemblyPath);
        _runner = new NUnitTestAssemblyRunner(new NUnitAssemblyBuilder());
    }

    /// <summary>NUnit runs on the calling thread and keeps it for the whole run.</summary>
    protected override Task<TestRunResponse> ExecuteAsync(
        TestRunRequest request,
        ITestEventSink eventSink,
        IHostTurns turns,
        CancellationToken cancellationToken) =>
        Task.FromResult(Execute(request, eventSink, cancellationToken));

    private TestRunResponse Execute(
        TestRunRequest request,
        ITestEventSink eventSink,
        CancellationToken cancellationToken)
    {
        EnsureLoaded();

        var filter = request.Selection.Kind switch
        {
            TestSelectionKind.All => NUnitFilterFactory.Create(null),
            TestSelectionKind.FrameworkFilter when string.Equals(
                    request.Selection.FilterFormat, NUnitFilterFactory.XmlFilterFormat, StringComparison.Ordinal) =>
                NUnitFilterFactory.Create(request.Selection.FilterData),
            _ => throw new ArgumentException(
                "NUnit runtime expects All or a '" + NUnitFilterFactory.XmlFilterFormat
                + "' FrameworkFilter. The testhost run mapper resolves TestIds and Names.",
                nameof(request)),
        };
        using var traceScope = new TestRunTraceScope(CurrentTestFullName);
        var listener = new NUnitEventListener(
            request.RunId,
            eventSink,
            _locationProvider,
            traceScope);

        if (cancellationToken.IsCancellationRequested)
            return CreateCancelledResponse(request);

        // The main-thread dispatcher runs the whole run inside RunAsync on this thread,
        // so the stop request is armed before it starts.
        using var stopOnCancel = cancellationToken.Register(TryStopRun);
        using var foreignContext = new ForeignContextScope();
        _runner.RunAsync(listener, filter);

        var result = _runner.Result;
        var frameworkCases = result is null
            ? Array.Empty<TestCaseResult>()
            : NUnitResultMapper.MapRunResults(result, _locationProvider);
        var cases = listener.ApplyTraceOutput(
            NUnitRunResultMerger.Merge(frameworkCases, listener.GetAbortedCaseResults()));

        return CreateCompletedResponse(
            request,
            cases,
            cases.Any(testCase => testCase.Outcome == TestOutcomes.Cancelled));
    }

    private void TryStopRun()
    {
        try
        {
            _runner.StopRun();
        }
        catch (NotSupportedException)
        {
            // NUnit's MainThreadWorkItemDispatcher cannot cancel in-flight tests.
        }
    }

    private static string? CurrentTestFullName()
    {
        var name = global::NUnit.Framework.Internal.TestExecutionContext.CurrentContext.CurrentTest.FullName;
        return string.IsNullOrEmpty(name) ? null : name;
    }

    private void EnsureLoaded()
    {
        if (_loaded)
            return;

        var settings = NUnitRuntimeSettings.Create(Path.GetDirectoryName(AssemblyPath)!);
        _runner.Load(_testAssembly, settings);
        _loaded = true;
    }
}

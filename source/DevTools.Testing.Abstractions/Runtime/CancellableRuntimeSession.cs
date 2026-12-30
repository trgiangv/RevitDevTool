using DevTools.Testing.Abstractions.Contracts;

namespace DevTools.Testing.Abstractions.Runtime;

/// <summary>
/// Shared run lifecycle for engine-driven runtime sessions (NUnit, TUnit, MSTest):
/// one run at a time, assembly-path validation and the common response and event
/// shapes. The run token is the request token: the pipe disconnect cancels it.
/// Subclasses implement only <see cref="ExecuteAsync"/>.
/// </summary>
public abstract class CancellableRuntimeSession : ITestingRuntimeSession
{
    private readonly string _frameworkName;
    private readonly SemaphoreSlim _executionGate = new(1, 1);
    private volatile bool _disposed;

    protected CancellableRuntimeSession(string frameworkName, string assemblyPath, string generationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(frameworkName);
        ArgumentException.ThrowIfNullOrWhiteSpace(assemblyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(generationId);
        _frameworkName = frameworkName;
        AssemblyPath = Path.GetFullPath(assemblyPath);
        GenerationId = generationId;
    }

    public string GenerationId { get; }

    protected string AssemblyPath { get; }

    /// <summary>Runs under the session gate, taken on the calling host thread, with the request token.</summary>
    public async Task<TestRunResponse> RunAsync(
        TestRunRequest request,
        ITestEventSink eventSink,
        IHostTurns turns,
        CancellationToken cancellationToken)
    {
        _executionGate.Wait(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            ValidateAssembly(request.Assembly.Path);
            return await ExecuteAsync(request, eventSink, turns, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _executionGate.Release();
        }
    }

    /// <summary>Runs the request. The token is the request token.</summary>
    protected abstract Task<TestRunResponse> ExecuteAsync(
        TestRunRequest request,
        ITestEventSink eventSink,
        IHostTurns turns,
        CancellationToken cancellationToken);

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
            _disposed = true;
    }

    protected TestRunResponse CreateCancelledResponse(TestRunRequest request) =>
        new(
            request.RunId,
            request.FrameworkId,
            GenerationId,
            [],
            true,
            null,
            null);

    protected TestRunResponse CreateEmptyResponse(TestRunRequest request) =>
        new(
            request.RunId,
            request.FrameworkId,
            GenerationId,
            [],
            false,
            null,
            null);

    protected TestRunResponse CreateInvalidSelectionResponse(TestRunRequest request, string message) =>
        new(
            request.RunId,
            request.FrameworkId,
            GenerationId,
            [],
            false,
            TestingErrorCodes.InvalidRequest,
            message);

    protected TestRunResponse CreateCompletedResponse(
        TestRunRequest request,
        IReadOnlyList<TestCaseResult> results,
        bool cancelled) =>
        new(
            request.RunId,
            request.FrameworkId,
            GenerationId,
            results,
            cancelled,
            null,
            null);

    protected static void PublishResults(
        Guid runId,
        IReadOnlyList<TestCaseResult> results,
        ITestEventSink eventSink)
    {
        foreach (var result in results)
        {
            if (!string.IsNullOrWhiteSpace(result.Output))
            {
                eventSink.Publish(new TestEvent(
                    runId,
                    TestEventKinds.Output,
                    null,
                    result.Output,
                    null));
            }

            eventSink.Publish(new TestEvent(
                runId,
                TestEventKinds.Case,
                result,
                null,
                null));
        }
    }

    private void ValidateAssembly(string requestAssemblyPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestAssemblyPath);
        var normalized = Path.GetFullPath(requestAssemblyPath);
        if (!string.Equals(normalized, AssemblyPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"Assembly path '{normalized}' does not match the {_frameworkName} session assembly '{AssemblyPath}'.",
                nameof(requestAssemblyPath));
        }
    }
}

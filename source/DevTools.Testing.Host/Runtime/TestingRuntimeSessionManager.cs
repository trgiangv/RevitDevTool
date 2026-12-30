using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Runtime;
using DevTools.Testing.Host.Loading;

namespace DevTools.Testing.Host.Runtime;

public interface ITestingRuntimeSessionFactory
{
    ITestingRuntimeSession Create(TestingGenerationManifest generation);
}

public sealed record TestingGenerationRetirementDiagnostic(
    string GenerationId,
    string Code,
    string Message);

public interface ITestingRuntimeSessionRetirementDiagnostics
{
    TestingGenerationRetirementDiagnostic? GetRetirementDiagnostic();
}

public sealed class NullTestEventSink : ITestEventSink
{
    public static NullTestEventSink Instance { get; } = new();
    private NullTestEventSink() { }
    public void Publish(TestEvent testingEvent) { }
}

public sealed class TestingRuntimeSessionManager(TestingGenerationStore generations, ITestingGenerationPolicy policy, ITestingRuntimeSessionFactory factory) : IDisposable
{
    private readonly TestingGenerationStore _generations = generations ?? throw new ArgumentNullException(nameof(generations));
    private readonly ITestingGenerationPolicy _policy = policy ?? throw new ArgumentNullException(nameof(policy));
    private readonly ITestingRuntimeSessionFactory _factory = factory ?? throw new ArgumentNullException(nameof(factory));
    private readonly SemaphoreSlim _operationLock = new(1, 1);
    private readonly Lock _stateLock = new();
    private readonly Dictionary<string, ManagedSession> _sessions = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TaskCompletionSource<bool> _abandoned = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<TestingGenerationRetirementDiagnostic> _retainedDiagnostics = [];
    private TestingGenerationRetirementDiagnostic? _pendingRetirementDiagnostic;
    private bool _disposed;

    public string? CurrentGenerationId { get; private set; }
    public bool IsOperationActive => _operationLock.CurrentCount == 0;
    public int RetainedGenerationCount { get { lock (_stateLock) return _retainedDiagnostics.Count; } }
    public IReadOnlyList<TestingGenerationRetirementDiagnostic> RetainedGenerationDiagnostics
    {
        get { lock (_stateLock) return _retainedDiagnostics.ToList(); }
    }

    /// <summary>
    /// Runs on the calling host thread until the session gives it back. A run that is between two
    /// turns when the manager is disposed is abandoned: its next turn would never come.
    /// </summary>
    public async Task<TestRunResponse> RunAsync(
        TestRunRequest request,
        ITestEventSink eventSink,
        IHostTurns turns,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(eventSink);
        using var run = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        _operationLock.Wait(run.Token);
        try
        {
            var session = Acquire(request.Assembly.Path);
            TestRunResponse response;
            try
            {
                var running = session.Session.RunAsync(request, eventSink, turns, run.Token);
                await Task.WhenAny(running, _abandoned.Task).ConfigureAwait(false);
                response = running.IsCompleted
                    ? await running.ConfigureAwait(false)
                    : throw new OperationCanceledException(run.Token);
            }
            catch (Exception ex) when (IsSessionFailure(ex, run.Token))
            {
                RetireFailed(session);
                throw;
            }
            finally
            {
                RetireObsolete();
            }

            return EnrichWithRetirementDiagnostic(response);
        }
        finally
        {
            _operationLock.Release();
        }
    }

    private ManagedSession Acquire(string assemblyPath)
    {
        var manifest = _generations.Build(_policy, assemblyPath);
        lock (_stateLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            ManagedSession session;
            if (_sessions.TryGetValue(manifest.GenerationId, out var existing))
            {
                session = existing;
            }
            else
            {
                session = new ManagedSession(manifest, _factory.Create(manifest));
                _sessions.Add(manifest.GenerationId, session);
            }

            SetCurrent(session);
            return session;
        }
    }

    private void SetCurrent(ManagedSession current)
    {
        foreach (var session in _sessions.Values) session.IsCurrent = ReferenceEquals(session, current);
        CurrentGenerationId = current.Manifest.GenerationId;
    }

    private static bool IsSessionFailure(Exception exception, CancellationToken cancellationToken) =>
        exception is not (ArgumentException or TestingRuntimeIncompatibleException)
        && !(exception is OperationCanceledException && cancellationToken.IsCancellationRequested);

    private void RetireFailed(ManagedSession failed)
    {
        lock (_stateLock)
        {
            if (!_sessions.Remove(failed.Manifest.GenerationId))
                return;

            if (failed.IsCurrent)
                CurrentGenerationId = null;
        }

        try
        {
            Retire(failed);
        }
        catch (Exception)
        {
            // ignore
        }
    }

    private void RetireObsolete()
    {
        List<ManagedSession> obsolete;
        lock (_stateLock)
            obsolete = _sessions.Values.Where(session => !session.IsCurrent).ToList();

        foreach (var session in obsolete)
        {
            Retire(session);
            lock (_stateLock) _sessions.Remove(session.Manifest.GenerationId);
        }
    }

    public void Dispose()
    {
        lock (_stateLock)
        {
            if (_disposed) return;
            _disposed = true;
        }

        // A run in progress holds the operation lock; cancelling its token ends it
        // before the sessions are retired.
        _lifetime.Cancel();
        _abandoned.TrySetResult(true);
        _operationLock.Wait();
        try
        {
            List<ManagedSession> sessions;
            lock (_stateLock)
            {
                sessions = _sessions.Values.ToList();
                _sessions.Clear();
                CurrentGenerationId = null;
            }

            foreach (var session in sessions)
                Retire(session);
        }
        finally
        {
            _operationLock.Release();
        }
    }

    private sealed class ManagedSession(TestingGenerationManifest manifest, ITestingRuntimeSession session)
    {
        internal TestingGenerationManifest Manifest { get; } = manifest;
        internal ITestingRuntimeSession Session { get; } = session;
        internal bool IsCurrent { get; set; }
    }

    private void Retire(ManagedSession session)
    {
        session.Session.Dispose();
        if (session.Session is ITestingRuntimeSessionRetirementDiagnostics diagnostics
            && diagnostics.GetRetirementDiagnostic() is { } diagnostic)
        {
            lock (_stateLock)
            {
                _retainedDiagnostics.Add(diagnostic);
                _pendingRetirementDiagnostic = diagnostic;
            }
        }
    }

    private TestRunResponse EnrichWithRetirementDiagnostic(TestRunResponse response)
    {
        TestingGenerationRetirementDiagnostic? diagnostic;
        lock (_stateLock)
        {
            diagnostic = _pendingRetirementDiagnostic;
            _pendingRetirementDiagnostic = null;
        }

        return diagnostic is null || response.DiagnosticCode is not null
            ? response
            : response with { DiagnosticCode = diagnostic.Code, DiagnosticMessage = diagnostic.Message };
    }

}

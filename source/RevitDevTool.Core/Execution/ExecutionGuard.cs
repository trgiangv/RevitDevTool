using DevTools.Execution.Abstractions;

namespace RevitDevTool.Core.Execution;

/// <summary>
/// Factory that creates combined dialog + failure suppression scopes based on mode.
/// Pure Revit-layer component — no logging dependencies.
/// Registered as singleton in DI; injected into <c>RevitHostContextExecutor</c>.
/// </summary>
public sealed class ExecutionGuard : IExecutionGuard
{
    private SuppressedEvents? _lastEvents;

    public bool HadRollback => _lastEvents?.HadRollback ?? false;
    public string? RollbackSummary => _lastEvents?.GetRollbackSummary();
    public IReadOnlyList<string> Dialogs => _lastEvents?.Dialogs ?? [];
    public string? LastLogSummary => _lastEvents?.ToLogSummary();

    public IDisposable Begin(ExecutionGuardMode mode)
    {
        if (mode == ExecutionGuardMode.Passthrough)
        {
            _lastEvents = null;
            return NoOpDisposable.Instance;
        }

        var events = new SuppressedEvents();
        _lastEvents = events;
        return new ActiveScope(events);
    }

    private sealed class ActiveScope(SuppressedEvents events) : IDisposable
    {
        private readonly DialogSuppressionScope _dialogScope = new(events);
        private readonly FailureSuppressionScope _failureScope = new(events);
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _failureScope.Dispose();
            _dialogScope.Dispose();
        }
    }

    private sealed class NoOpDisposable : IDisposable
    {
        internal static readonly NoOpDisposable Instance = new();
        public void Dispose() { }
    }
}

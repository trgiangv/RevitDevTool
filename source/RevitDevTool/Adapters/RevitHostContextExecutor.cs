using DevTools.Testing.Abstractions.Runtime;
using Microsoft.Extensions.Logging;
using RevitDevTool.Core;
using RevitDevTool.Core.Execution;
using ZLogger;
namespace RevitDevTool.Adapters;

public sealed class RevitHostContextExecutor(
    IExecutionGuard executionGuard,
    ILogger<RevitHostContextExecutor> logger) : IHostContextExecutor, IHostTurns
{
    public string? Refusal =>
        RevitContext.Application.Documents.Cast<Document>().Any(document => document.IsModifiable)
            ? "The test left a transaction open across an await. Close the transaction before the await."
            : null;

    public Task NextAsync(Action turn) =>
        RevitContextExecutor.RaiseNextAsync(() => Guarded(turn, ExecutionGuardMode.Suppress));

    public Task<T> ExecuteAsync<T>(Func<T> handler, CancellationToken token = default)
    {
        var mode = ExecutionGuardContext.Mode;
        return RevitContextExecutor.RaiseAsync(() =>
        {
            using var scope = executionGuard.Begin(mode);
            try
            {
                return handler();
            }
            finally
            {
                PublishGuardResult();
            }
        }, token);
    }

    public Task ExecuteAsync(Action action, CancellationToken token = default)
    {
        var mode = ExecutionGuardContext.Mode;
        return RevitContextExecutor.RaiseAsync(() => Guarded(action, mode), token);
    }

    private void Guarded(Action action, ExecutionGuardMode mode)
    {
        using var scope = executionGuard.Begin(mode);
        try
        {
            action();
        }
        finally
        {
            PublishGuardResult();
        }
    }

    private void PublishGuardResult()
    {
        if (executionGuard.HadRollback)
        {
            var summary = executionGuard.RollbackSummary;
            ExecutionGuardContext.RollbackSummary = summary;
            logger.ZLogWarning($"[ExecutionGuard] {summary}");
        }

        foreach (var dialog in executionGuard.Dialogs)
            logger.ZLogInformation($"[ExecutionGuard] {dialog}");

        var logSummary = executionGuard.LastLogSummary;
        if (!string.IsNullOrEmpty(logSummary))
            logger.ZLogDebug($"[ExecutionGuard] {logSummary}");
    }
}

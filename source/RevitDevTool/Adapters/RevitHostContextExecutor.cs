using Microsoft.Extensions.Logging;
using RevitDevTool.Core;
using RevitDevTool.Core.Execution;
using ZLogger;
namespace RevitDevTool.Adapters;

public sealed class RevitHostContextExecutor(
    IExecutionGuard executionGuard,
    ILogger<RevitHostContextExecutor> logger) : IHostContextExecutor
{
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
        return RevitContextExecutor.RaiseAsync(() =>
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
        }, token);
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

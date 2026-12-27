using DevTools.Execution.Abstractions;
using System.Runtime.ExceptionServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace AcadDevTool.Core;

/// <summary>
/// Runs work in one of the two AutoCAD execution contexts: the command context of the active drawing,
/// or application context.
/// </summary>
public static class AcadContextExecutor
{
    /// <summary>
    /// Runs the handler in the command context of the active drawing. With no drawing open, or already
    /// inside a command, it runs at once. Call it on the AutoCAD UI thread.
    /// </summary>
    public static async Task<T> RunInCommandContextAsync<T>(Func<T> handler, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var docs = AcApp.DocumentManager;
        if (docs.MdiActiveDocument is null || !docs.IsApplicationContext)
            return handler();

        T result = default!;
        ExceptionDispatchInfo? failure = null;
        await docs.ExecuteInCommandContextAsync(_ =>
        {
            try
            {
                token.ThrowIfCancellationRequested();
                result = handler();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }

            return Task.CompletedTask;
        }, null);

        failure?.Throw();
        return result;
    }

    /// <summary>
    /// Runs the handler in application context, when AutoCAD is idle. A drawing cannot close, and Plant 3D
    /// Project Manager cannot download one, from inside the command context of a drawing.
    /// </summary>
    public static async Task<T> ExecuteWhenIdleAsync<T>(this IHostContextExecutor hostContext, Func<T> handler, CancellationToken token)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        await hostContext.ExecuteAsync(() => { AcApp.Idle += RunOnce; }, token).ConfigureAwait(false);
        return await done.Task.ConfigureAwait(false);

        void RunOnce(object? sender, EventArgs e)
        {
            AcApp.Idle -= RunOnce;
            try
            {
                done.TrySetResult(handler());
            }
            catch (Exception ex)
            {
                done.TrySetException(ex);
            }
        }
    }
}

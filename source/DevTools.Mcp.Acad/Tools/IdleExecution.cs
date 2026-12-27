using DevTools.Execution.Abstractions;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace DevTools.Mcp.Acad.Tools;

/// <summary>
/// Runs work in application context, when AutoCAD is idle. A drawing cannot close, and Plant 3D
/// Project Manager cannot open one, from inside the command context of a drawing.
/// </summary>
internal static class IdleExecution
{
    public static async Task<T> ExecuteWhenIdleAsync<T>(this IHostContextExecutor hostContext, Func<T> work, CancellationToken cancellationToken)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        await hostContext.ExecuteAsync(() => { AcApp.Idle += RunOnce; }, cancellationToken).ConfigureAwait(false);
        return await done.Task.ConfigureAwait(false);

        void RunOnce(object? sender, EventArgs e)
        {
            AcApp.Idle -= RunOnce;
            try
            {
                done.TrySetResult(work());
            }
            catch (Exception ex)
            {
                done.TrySetException(ex);
            }
        }
    }
}

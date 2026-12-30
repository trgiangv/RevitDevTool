using RevitDevTool.Core.Dispatchers;
namespace RevitDevTool.Core;

/// <summary>
///     Dispatches delegates to the Revit main thread via <see cref="ExternalEvent"/>.
/// </summary>
/// <remarks>
///     <para>
///         <c>Raise</c> methods are fire-and-forget; exceptions are traced but not propagated.<br/>
///         <c>RaiseAsync</c> methods return a <see cref="Task"/> that completes (or faults)
///         when the delegate finishes on the Revit thread.
///     </para>
///     <para>
///         The public surface is intentionally sync-only: the delegate runs inside the Revit API
///         callback, and the returned <see cref="Task"/> only represents completion, not an
///         extended API-context lifetime. Do not assume any continuation after an awaited external
///         operation is still inside a valid Revit API context unless you re-enter through another
///         dispatcher call.
///     </para>
///     <para>
///         All requests are processed <b>FIFO</b>. If the caller is already on the Revit thread
///         inside an API context and no requests are pending, the delegate executes synchronously
///         without queuing.
///     </para>
/// </remarks>
[PublicAPI]
public static class RevitContextExecutor
{
    private static readonly RevitDispatcher Dispatcher = new();

    /// <summary>
    ///     Queues <paramref name="action"/> for fire-and-forget execution on the Revit thread.
    /// </summary>
    /// <param name="action">
    ///     The delegate to execute. Receives the current <see cref="UIApplication"/>.
    /// </param>
    /// <exception cref="System.ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
    public static void Raise(Action<UIApplication> action)
    {
        Dispatcher.Post(action);
    }

    /// <inheritdoc cref="Raise(System.Action{Autodesk.Revit.UI.UIApplication})"/>
    /// <param name="action">The delegate to execute.</param>
    public static void Raise(Action action)
    {
        Dispatcher.Post(action);
    }

    /// <summary>
    ///     Queues <paramref name="action"/> for the next turn of the external event. It never runs inline,
    ///     so Revit has left the current API call, or event handler, before it starts.
    /// </summary>
    /// <param name="action">
    ///     The delegate to execute. Receives the current <see cref="UIApplication"/>.
    /// </param>
    /// <exception cref="System.ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
    public static void RaiseNext(Action<UIApplication> action)
    {
        Dispatcher.PostNext(action);
    }

    /// <summary>
    ///     Queues <paramref name="action"/> for execution on the Revit thread and returns a
    ///     <see cref="Task"/> that completes when the delegate finishes.
    /// </summary>
    /// <param name="action">
    ///     The delegate to execute. Receives the current <see cref="UIApplication"/>.
    /// </param>
    /// <param name="token">Optional cancellation token.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
    public static Task RaiseAsync(Action<UIApplication> action, CancellationToken token = default)
    {
        return Dispatcher.InvokeAsync(action, token);
    }

    /// <inheritdoc cref="RaiseAsync(Action{Autodesk.Revit.UI.UIApplication}, CancellationToken)"/>
    /// <param name="action">The delegate to execute.</param>
    /// <param name="token">Optional cancellation token.</param>
    public static Task RaiseAsync(Action action, CancellationToken token = default)
    {
        return Dispatcher.InvokeAsync(action, token);
    }

    /// <summary>
    ///     Queues <paramref name="action"/> like <see cref="RaiseNext"/> and returns a
    ///     <see cref="Task"/> that completes when the delegate finishes.
    /// </summary>
    /// <param name="action">The delegate to execute.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
    public static Task RaiseNextAsync(Action action)
    {
        return Dispatcher.InvokeNextAsync(action);
    }

    /// <summary>
    ///     Queues <paramref name="handler"/> for execution on the Revit thread and returns a
    ///     <see cref="Task{T}"/> containing the result.
    /// </summary>
    /// <typeparam name="T">Return type of <paramref name="handler"/>.</typeparam>
    /// <param name="handler">
    ///     The delegate to execute. Receives the current <see cref="UIApplication"/>.
    /// </param>
    /// <param name="token">Optional cancellation token.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
    public static Task<T> RaiseAsync<T>(Func<UIApplication, T> handler, CancellationToken token = default)
    {
        return Dispatcher.InvokeAsync(handler, token);
    }

    /// <inheritdoc cref="RaiseAsync{T}(Func{Autodesk.Revit.UI.UIApplication, T}, CancellationToken)"/>
    /// <param name="handler">The delegate to execute.</param>
    /// <param name="token">Optional cancellation token.</param>
    public static Task<T> RaiseAsync<T>(Func<T> handler, CancellationToken token = default)
    {
        return Dispatcher.InvokeAsync(handler, token);
    }
}

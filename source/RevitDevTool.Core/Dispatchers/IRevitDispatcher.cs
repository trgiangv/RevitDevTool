namespace RevitDevTool.Core.Dispatchers;

public interface IRevitDispatcher
{
    /// <summary>
    /// Queues a fire-and-forget action for execution in the Revit API context.
    /// Exceptions are traced but not propagated.
    /// </summary>
    void Post(Action<UIApplication> action);

    /// <summary>
    /// Queues a fire-and-forget action for execution in the Revit API context.
    /// Exceptions are traced but not propagated.
    /// </summary>
    void Post(Action action);

    /// <summary>
    /// Queues an action for the next turn of the external event. It never runs inside the caller's
    /// call, nor in the turn that is running now. Exceptions are traced but not propagated.
    /// </summary>
    void PostNext(Action<UIApplication> action);

    /// <summary>
    /// Queues an action for execution in the Revit API context.
    /// The returned task completes when the action finishes.
    /// Exceptions are propagated through the task.
    /// </summary>
    Task InvokeAsync(Action<UIApplication> action, CancellationToken token = default);

    /// <summary>
    /// Queues an action for execution in the Revit API context.
    /// The returned task completes when the action finishes.
    /// Exceptions are propagated through the task.
    /// </summary>
    Task InvokeAsync(Action action, CancellationToken token = default);

    /// <summary>
    /// Queues a function for execution in the Revit API context.
    /// The returned task completes with the function result.
    /// Exceptions are propagated through the task.
    /// </summary>
    Task<T> InvokeAsync<T>(Func<UIApplication, T> handler, CancellationToken token = default);

    /// <summary>
    /// Queues a function for execution in the Revit API context.
    /// The returned task completes with the function result.
    /// Exceptions are propagated through the task.
    /// </summary>
    Task<T> InvokeAsync<T>(Func<T> handler, CancellationToken token = default);

    /// <summary>
    /// Queues an action like <see cref="PostNext"/>. The returned task completes when the action finishes.
    /// Exceptions are propagated through the task.
    /// </summary>
    Task InvokeNextAsync(Action action);
}

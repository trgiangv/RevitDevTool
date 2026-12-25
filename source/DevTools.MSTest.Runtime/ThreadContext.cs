using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;

namespace DevTools.Testing.Mtp;

/// <summary>
/// The thread that called <see cref="Run"/>, as a work queue. TUnit and MSTest run their
/// engine on the thread pool; the calling host thread executes the test code they send
/// here until the engine ends. Linked into DevTools.TUnit.Runtime.
/// </summary>
internal sealed class ThreadContext : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];
    private readonly int _threadId = Environment.CurrentManagedThreadId;

    private ThreadContext()
    {
    }

    /// <summary>Runs <paramref name="engine"/> on the thread pool and its test code on this thread.</summary>
    public static T Run<T>(Func<ThreadContext, Task<T>> engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        var captured = Current;
        var context = new ThreadContext();
        try
        {
            var run = Task.Run(() => engine(context));
            run.ContinueWith(
                _ => context._queue.CompleteAdding(),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            var failure = context.Drain();
            var result = run.GetAwaiter().GetResult();
            failure?.Throw();
            return result;
        }
        finally
        {
            SetSynchronizationContext(captured);
        }
    }

    /// <summary>Runs <paramref name="body"/> on the host thread and blocks the caller until it returns.</summary>
    public T Invoke<T>(Func<T> body) =>
        InvokeAsync(() => new ValueTask<T>(body())).AsTask().GetAwaiter().GetResult();

    /// <summary>Runs <paramref name="body"/>, with its continuations, on the host thread.</summary>
    public ValueTask<T> InvokeAsync<T>(Func<ValueTask<T>> body)
    {
        if (Environment.CurrentManagedThreadId == _threadId)
            return body();

        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var flow = ExecutionContext.Capture();
        Post(
            _ =>
            {
                if (flow is null)
                    Start();
                else
                    ExecutionContext.Run(flow, _ => Start(), null);
            },
            null);
        return new ValueTask<T>(completion.Task);

        void Start()
        {
            SetSynchronizationContext(this);
            _ = CompleteAsync(body, completion);
        }
    }

    public override void Post(SendOrPostCallback d, object? state)
    {
        try
        {
            _queue.Add((d, state));
        }
        catch (InvalidOperationException)
        {
            base.Post(d, state);
        }
    }

    public override void Send(SendOrPostCallback d, object? state) =>
        Invoke(() =>
        {
            d(state);
            return true;
        });

    public override SynchronizationContext CreateCopy() => this;

    private static async Task CompleteAsync<T>(Func<ValueTask<T>> body, TaskCompletionSource<T> completion)
    {
        try
        {
            completion.SetResult(await body());
        }
        catch (Exception exception)
        {
            completion.SetException(exception);
        }
    }

    private ExceptionDispatchInfo? Drain()
    {
        ExceptionDispatchInfo? failure = null;
        foreach (var (callback, state) in _queue.GetConsumingEnumerable())
        {
            SetSynchronizationContext(this);
            try
            {
                callback(state);
            }
            catch (Exception exception)
            {
                failure ??= ExceptionDispatchInfo.Capture(exception);
            }
        }

        return failure;
    }
}

using DevTools.Testing.Abstractions.Runtime;
using System.Runtime.ExceptionServices;

namespace DevTools.Testing.Mtp;

/// <summary>
/// The host thread as a work queue. TUnit and MSTest run their engine on the thread pool and
/// send test code here. The host thread stays in a turn while no test waits, so the next test
/// starts at once. After each step that leaves a test waiting in an <c>await</c> the turn ends
/// and the host gets its thread back. Linked into DevTools.TUnit.Runtime.
/// </summary>
internal sealed class ThreadContext : SynchronizationContext
{
    private readonly IHostTurns _turns;
    private readonly CancellationToken _cancellation;
    private readonly object _gate = new();
    private readonly Queue<(SendOrPostCallback Callback, object? State)> _queue = new();
    private readonly TaskCompletionSource<bool> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _turnThread = Environment.CurrentManagedThreadId;
    private bool _scheduled;
    private bool _ended;
    private int _waiting;
    private string? _refusal;
    private ExceptionDispatchInfo? _failure;

    private ThreadContext(IHostTurns turns, CancellationToken cancellation)
    {
        _turns = turns;
        _cancellation = cancellation;
    }

    /// <summary>
    /// Runs <paramref name="engine"/> on the thread pool and its test code on this thread. The call
    /// returns when the engine ends or when the first test waits; later turns finish the run.
    /// </summary>
    public static async Task<T> RunAsync<T>(
        IHostTurns turns,
        Func<ThreadContext, Task<T>> engine,
        CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(turns);
        ArgumentNullException.ThrowIfNull(engine);
        var context = new ThreadContext(turns, cancellation);
        using var wake = cancellation.Register(context.Wake);
        var run = Task.Run(() => engine(context), CancellationToken.None);
        _ = run.ContinueWith(
            _ => context.End(),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        context.Turn();
        await context._closed.Task.ConfigureAwait(false);
        var result = await run.ConfigureAwait(false);
        context._failure?.Throw();
        return result;
    }

    /// <summary>Runs <paramref name="body"/> on the host thread and blocks the caller until it returns.</summary>
    public T Invoke<T>(Func<T> body) =>
        InvokeAsync(() => new ValueTask<T>(body())).AsTask().GetAwaiter().GetResult();

    /// <summary>
    /// Runs a test member on the host thread and blocks the caller until it returns. A member that
    /// is still waiting returns a task that ends on the host thread.
    /// </summary>
    public object? InvokeMember(Func<object?> member) =>
        Invoke(() => member() switch
        {
            Task { IsCompleted: false } task => Follow(task),
            ValueTask { IsCompleted: false } task => new ValueTask(Follow(task.AsTask())),
            var result => result,
        });

    /// <summary>Runs <paramref name="body"/>, with its continuations, on the host thread.</summary>
    public ValueTask<T> InvokeAsync<T>(Func<ValueTask<T>> body)
    {
        if (Environment.CurrentManagedThreadId == Volatile.Read(ref _turnThread))
            return body();

        var completion = NewCompletion<T>();
        var flow = ExecutionContext.Capture();
        var queued = TryPost(
            _ =>
            {
                if (flow is null)
                    Start();
                else
                    ExecutionContext.Run(flow, _ => Start(), null);
            },
            null);
        if (!queued)
            throw new ObjectDisposedException(nameof(ThreadContext));

        return new ValueTask<T>(completion.Task);

        void Start()
        {
            SetSynchronizationContext(this);
            _ = CompleteAsync(body, completion);
        }
    }

    /// <summary>Queues a continuation. One that comes after the run is dropped: no thread may run it.</summary>
    public override void Post(SendOrPostCallback d, object? state) => TryPost(d, state);

    public override void Send(SendOrPostCallback d, object? state) =>
        Invoke(() =>
        {
            d(state);
            return true;
        });

    public override SynchronizationContext CreateCopy() => this;

    private static TaskCompletionSource<T> NewCompletion<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private Task Follow(Task task)
    {
        var completion = NewCompletion<bool>();
        _ = CompleteAsync(
            async () =>
            {
                await task;
                return true;
            },
            completion);
        return completion.Task;
    }

    private async Task CompleteAsync<T>(Func<ValueTask<T>> body, TaskCompletionSource<T> completion)
    {
        _waiting++;
        T result = default!;
        Exception? failure = null;
        try
        {
            result = await body();
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        _waiting--;
        if (_refusal is { } refusal)
        {
            _refusal = null;
            failure = new InvalidOperationException(refusal, failure);
        }

        if (failure is null)
            completion.SetResult(result);
        else
            completion.SetException(failure);
    }

    private void Turn()
    {
        var captured = Current;
        lock (_gate)
        {
            _scheduled = false;
            _turnThread = Environment.CurrentManagedThreadId;
        }

        try
        {
            var keepsThread = true;
            while (TryTake(keepsThread, out var work))
            {
                SetSynchronizationContext(this);
                try
                {
                    work.Callback(work.State);
                }
                catch (Exception exception)
                {
                    _failure ??= ExceptionDispatchInfo.Capture(exception);
                }

                keepsThread = _waiting == 0 || IsRefused();
            }
        }
        finally
        {
            SetSynchronizationContext(captured);
        }
    }

    private bool IsRefused()
    {
        if (_turns.Refusal is not { } refusal)
            return false;

        _refusal = refusal;
        return true;
    }

    private bool TryTake(bool keepsThread, out (SendOrPostCallback Callback, object? State) work)
    {
        var schedules = false;
        lock (_gate)
        {
            while (keepsThread && _queue.Count == 0 && !_ended && !(_waiting > 0 && _cancellation.IsCancellationRequested))
                Monitor.Wait(_gate);

            if (keepsThread && _queue.Count > 0)
            {
                work = _queue.Dequeue();
                return true;
            }

            work = default;
            _turnThread = 0;
            schedules = NeedsTurn();
            CloseWhenDone();
        }

        if (schedules)
            _ = NextTurnAsync();
        return false;
    }

    private bool TryPost(SendOrPostCallback callback, object? state)
    {
        bool schedules;
        lock (_gate)
        {
            if (_closed.Task.IsCompleted)
                return false;

            _queue.Enqueue((callback, state));
            Monitor.PulseAll(_gate);
            schedules = NeedsTurn();
        }

        if (schedules)
            _ = NextTurnAsync();
        return true;
    }

    private bool NeedsTurn()
    {
        if (_turnThread != 0 || _scheduled || _queue.Count == 0)
            return false;

        _scheduled = true;
        return true;
    }

    private async Task NextTurnAsync()
    {
        try
        {
            await _turns.NextAsync(Turn).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _closed.TrySetException(exception);
        }
    }

    private void Wake()
    {
        lock (_gate)
            Monitor.PulseAll(_gate);
    }

    private void End()
    {
        lock (_gate)
        {
            _ended = true;
            Monitor.PulseAll(_gate);
            CloseWhenDone();
        }
    }

    private void CloseWhenDone()
    {
        if (_ended && _turnThread == 0 && _queue.Count == 0)
            _closed.TrySetResult(true);
    }
}

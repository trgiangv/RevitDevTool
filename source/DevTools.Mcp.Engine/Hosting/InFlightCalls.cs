using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;

namespace DevTools.Mcp.Engine.Hosting;

public sealed class InFlightCalls : IConfigureOptions<McpServerOptions>, IHostedService, IDisposable
{
    public static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

    private readonly Lock _lock = new();
    private readonly Action _compact;
    private readonly ITimer _idle;
    private int _count;

    public InFlightCalls() : this(TimeProvider.System, Compact)
    {
    }

    internal InFlightCalls(TimeProvider time, Action compact)
    {
        _compact = compact;
        _idle = time.CreateTimer(_ => OnIdle(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public int Count => Volatile.Read(ref _count);

    public void Configure(McpServerOptions options) =>
        options.Filters.Request.CallToolFilters.Add(next => async (request, cancellationToken) =>
        {
            Enter();
            try
            {
                return await next(request, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                Exit();
            }
        });

    public Task StartAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_count == 0)
                _idle.Change(IdleDelay, Timeout.InfiniteTimeSpan);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _idle.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        return Task.CompletedTask;
    }

    public async Task WaitIdleAsync(TimeSpan timeout)
    {
        using var source = new CancellationTokenSource(timeout);
        try
        {
            while (Count > 0)
                await Task.Delay(PollInterval, source.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // ignore
        }
    }

    internal void Enter()
    {
        lock (_lock)
        {
            _count++;
            _idle.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    internal void Exit()
    {
        lock (_lock)
        {
            if (--_count == 0)
                _idle.Change(IdleDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private void OnIdle()
    {
        lock (_lock)
        {
            if (_count == 0)
                _compact();
        }
    }

    private static void Compact() => GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);

    public void Dispose() => _idle.Dispose();
}

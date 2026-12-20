using DevTools.Mcp.Engine.Hosts;
using Microsoft.Extensions.Hosting;

namespace DevTools.Daemon.Core.Tunnel;

internal sealed class TunnelSessions(ITunnelStatusProvider tunnel, IHostSessions sessions) : IHostedService
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private CancellationTokenSource? _run;
    private Task? _loop;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        tunnel.StatusChanged += OnStatusChanged;
        return SyncAsync();
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        tunnel.StatusChanged -= OnStatusChanged;
        await _lock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            await StopLoopAsync().ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    private void OnStatusChanged(object? sender, TunnelStatusChangedArgs args) => _ = SyncAsync();

    private async Task SyncAsync()
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (tunnel.Status == TunnelStatus.Connected)
                StartLoop();
            else
                await StopLoopAsync().ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    private void StartLoop()
    {
        if (_run is not null) return;
        _run = new CancellationTokenSource();
        var token = _run.Token;
        _loop = Task.Run(() => sessions.RunAsync(token), CancellationToken.None);
    }

    private async Task StopLoopAsync()
    {
        if (_run is null) return;
        await _run.CancelAsync().ConfigureAwait(false);
        await _loop!.ConfigureAwait(false);
        _run.Dispose();
        _run = null;
        _loop = null;
    }
}

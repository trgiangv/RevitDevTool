using DevTools.Mcp.Engine.Hosting;
using Microsoft.Extensions.Hosting;

namespace DevTools.Mcp.Stdio;

internal sealed class ShutdownEventService(ShutdownEvent shutdownEvent, InFlightCalls inFlight, IHostApplicationLifetime lifetime) : BackgroundService
{
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(3);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.Run(async () =>
        {
            using var signal = new EventWaitHandle(false, EventResetMode.ManualReset, shutdownEvent.Name);
            if (WaitHandle.WaitAny([signal, stoppingToken.WaitHandle]) != 0)
                return;

            await inFlight.WaitIdleAsync(Grace).ConfigureAwait(false);
            lifetime.StopApplication();
        }, CancellationToken.None);
}

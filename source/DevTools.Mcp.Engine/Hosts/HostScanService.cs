using Microsoft.Extensions.Hosting;

namespace DevTools.Mcp.Engine.Hosts;

internal sealed class HostScanService(IHostSessions sessions) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => sessions.RunAsync(stoppingToken);
}

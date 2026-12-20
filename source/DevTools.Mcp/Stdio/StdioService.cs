using DevTools.Mcp.Engine.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ZLogger;

namespace DevTools.Mcp.Stdio;

internal sealed class StdioService(
    McpEngine engine,
    StdioStreams streams,
    IHostApplicationLifetime lifetime,
    ILogger<StdioService> logger) : BackgroundService
{
    private const string TransportName = "StdioDirect";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await engine.ServeAsync(streams.Input, streams.Output, TransportName, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // ignore
        }
        catch (Exception ex)
        {
            logger.ZLogWarning(ex, $"Stdio session ended with error");
        }
        finally
        {
            lifetime.StopApplication();
        }
    }
}

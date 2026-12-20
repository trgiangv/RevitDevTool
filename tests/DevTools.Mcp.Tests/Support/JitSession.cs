using DevTools.Mcp.Stdio;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using System.IO.Pipelines;

namespace DevTools.Mcp.Tests.Support;

internal sealed class JitSession : IAsyncDisposable
{
    private readonly IHost _host;

    private JitSession(IHost host, McpClient client)
    {
        _host = host;
        Client = client;
    }

    public McpClient Client { get; }

    public static async Task<JitSession> StartAsync(CancellationToken cancellationToken)
    {
        var toServer = new Pipe();
        var fromServer = new Pipe();
        var streams = new StdioStreams(toServer.Reader.AsStream(), fromServer.Writer.AsStream());
        var host = StdioProgram.CreateBuilder(streams, $"DevToolsMcp_Test_{Guid.NewGuid():N}").Build();
        await host.StartAsync(cancellationToken).ConfigureAwait(false);
        var transport = new StreamClientTransport(toServer.Writer.AsStream(), fromServer.Reader.AsStream(), NullLoggerFactory.Instance);
        var client = await McpClient.CreateAsync(transport, loggerFactory: NullLoggerFactory.Instance, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new JitSession(host, client);
    }

    public async ValueTask DisposeAsync()
    {
        try { await Client.DisposeAsync().ConfigureAwait(false); } catch { /* ignore */ }
        try { await _host.StopAsync().ConfigureAwait(false); } catch { /* ignore */ }
        _host.Dispose();
    }
}

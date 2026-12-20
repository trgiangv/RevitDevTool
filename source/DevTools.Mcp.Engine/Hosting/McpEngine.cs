using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DevTools.Mcp.Engine.Hosting;

public sealed class McpEngine(
    IEnumerable<IConfigureOptions<McpServerOptions>> configure,
    ILoggerFactory loggerFactory,
    IServiceProvider services)
{
    public async Task ServeAsync(Stream input, Stream output, string name, CancellationToken cancellationToken)
    {
        await using var server = McpServer.Create(
            new StreamServerTransport(input, output, name, loggerFactory),
            Options(),
            loggerFactory,
            services);
        await server.RunAsync(cancellationToken).ConfigureAwait(false);
    }

    internal McpServerOptions Options()
    {
        var options = new McpServerOptions
        {
            ToolCollection = [],
            PromptCollection = [],
            ResourceCollection = [],
            Capabilities = new ServerCapabilities
            {
                Tools = new ToolsCapability { ListChanged = false },
                Prompts = new PromptsCapability { ListChanged = false },
                Resources = new ResourcesCapability { ListChanged = false }
            }
        };

        foreach (var item in configure)
            item.Configure(options);

        McpLogFilters.Attach(options, loggerFactory);
        return options;
    }
}

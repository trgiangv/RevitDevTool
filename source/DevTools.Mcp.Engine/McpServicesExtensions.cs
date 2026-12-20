using DevTools.FileMetadata.Core;
using DevTools.Hosting;
using DevTools.Mcp.Engine.Hosting;
using DevTools.Mcp.Engine.Hosts;
using DevTools.Mcp.Engine.Prompts;
using DevTools.Mcp.Engine.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Extensions.Tasks;
using ModelContextProtocol.Server;

namespace DevTools.Mcp.Engine;

public static class McpServicesExtensions
{
    public static IServiceCollection AddMcp(this IServiceCollection services)
    {
        var taskStore = new InMemoryMcpTaskStore
        {
            DefaultTimeToLive = TimeSpan.FromMinutes(30),
            DefaultPollIntervalMs = 1000,
        };
        services.AddSingleton<IMcpTaskStore>(taskStore);
        services.AddMcpServer().WithTasks(taskStore, options =>
            options.ExecutionModeSelector = TaskSelection.Select);
        services.AddSingleton<InFlightCalls>();
        services.AddSingleton<IConfigureOptions<McpServerOptions>>(sp => sp.GetRequiredService<InFlightCalls>());
        services.AddHostedService(sp => sp.GetRequiredService<InFlightCalls>());

        services.AddSingleton<IMcpPipeScanner, McpPipeScanner>();
        services.AddSingleton<HostSessions>();
        services.AddSingleton<IHostSessions>(sp => sp.GetRequiredService<HostSessions>());
        services.AddSingleton(sp => ListHostsTool.Create(sp.GetRequiredService<IHostSessions>()));
        services.AddSingleton(sp => LaunchHostTool.Create(sp.GetRequiredService<IHostSessions>(), sp.GetRequiredService<IHostLaunchService>()));
        services.AddSingleton(sp => ReadFileInfoTool.Create(sp.GetRequiredService<IFileReaderCatalog>()));
        services.AddSingleton(sp => CodeModeTool.Create(sp.GetRequiredService<IHostSessions>()));
        services.AddSingleton(RevitCodePrompt.Create());
        services.AddSingleton(AcadCodePrompt.Create());
        services.AddSingleton<McpEngine>();
        return services;
    }

    public static IServiceCollection AddHostScan(this IServiceCollection services) =>
        services.AddHostedService<HostScanService>();
}

using DevTools.FileMetadata.Core;
using DevTools.Hosting;
using DevTools.Mcp.Engine.Hosting;
using DevTools.Mcp.Engine.Hosts;
using DevTools.Mcp.Engine.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Extensions.Skills;
using ModelContextProtocol.Extensions.Tasks;
using ModelContextProtocol.Server;

namespace DevTools.Mcp.Engine;

public static class McpServicesExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddMcp()
        {
            var taskStore = new InMemoryMcpTaskStore
            {
                DefaultTimeToLive = TimeSpan.FromMinutes(30),
                DefaultPollIntervalMs = 1000,
            };
            services.AddSingleton<IMcpTaskStore>(taskStore);
            services.AddMcpServer()
                .WithTasks(taskStore, options => options.ExecutionModeSelector = TaskSelection.Select)
                .WithSkillPackages(SkillPackages());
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
            services.AddSingleton<McpEngine>();
            return services;
        }

        public IServiceCollection AddHostScan() =>
            services.AddHostedService<HostScanService>();
    }

    private static IEnumerable<McpServerSkillPackage> SkillPackages() =>
        typeof(McpServicesExtensions).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("skills/", StringComparison.Ordinal))
            .GroupBy(name => name.Split('/')[1])
            .Select(skill => McpServerSkillPackage.Create(skill.Select(SkillFile)));

    private static McpServerSkillFile SkillFile(string name)
    {
        using var reader = new StreamReader(typeof(McpServicesExtensions).Assembly.GetManifestResourceStream(name)!);
        return McpServerSkillFile.FromText(name.Split('/', 3)[2], reader.ReadToEnd(), "text/markdown");
    }
}

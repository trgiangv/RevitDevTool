using DevTools.AssemblyIsolation;
using DevTools.Execution.External;
using DevTools.Hosting;
using DevTools.Logging;
using DevTools.Logging.Abstractions;
using DevTools.Logging.Options;
using DevTools.Testing.Abstractions.Runtime;
using DevTools.Testing.Host;
using DevTools.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RevitDevTool.Adapters;
using RevitDevTool.Core;
using RevitDevTool.Core.Execution;
using System.IO;

namespace RevitDevTool;

/// <summary>
/// The add-in with the test pipe only: no ribbon, no pages, no theme, no scripts, no MCP. A test
/// assembly then brings the only copy of every library it tests. Nothing here may name a type of
/// the UI libraries, because that would load them.
/// </summary>
internal static class TestingHost
{
    private const string Variable = "REVITDEVTOOL_TESTING_ONLY";

    private static IHost? _host;

    public static bool IsRequested { get; } = Environment.GetEnvironmentVariable(Variable) is "1";

    public static void Start()
    {
        var contentRoot = AppUtils.GetContentRootPath(RevitContext.Application.VersionNumber);
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = contentRoot,
            DisableDefaults = true,
        });

        builder.AddLoggingProvider();
        builder.Services
            .AddSingleton<IHostAppInfo, RevitHostAppInfo>()
            .AddSingleton<IExecutionGuard, ExecutionGuard>()
            .AddSingleton<RevitHostContextExecutor>()
            .AddSingleton<IHostContextExecutor>(sp => sp.GetRequiredService<RevitHostContextExecutor>())
            .AddSingleton<IHostTurns>(sp => sp.GetRequiredService<RevitHostContextExecutor>())
            .AddSingleton<HostAssemblies, RevitHostAssemblies>()
            .AddTestingHostServices()
            .AddHostedService<DevToolsPipeServer>();

        _host = builder.Build();
        _host.Services.GetRequiredService<IFileLogTarget>().Enable(new FileLoggingOptions { LogFolder = Path.Combine(contentRoot, "Logs") });
        _host.StartAsync().GetAwaiter().GetResult();
    }

    public static void Stop()
    {
        if (_host is null)
            return;

        _host.StopAsync().GetAwaiter().GetResult();
        _host.Dispose();
        _host = null;
    }
}

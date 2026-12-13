using DevTools.Execution.Diagnostics;
using DevTools.Execution.External;
using DevTools.Execution.External.Handlers;
using DevTools.Execution.External.Mcp.Backends;
using DevTools.Execution.External.Mcp.BuiltIn;
using DevTools.Execution.External.Mcp.Connections;
using DevTools.Execution.External.Mcp.Hosting;
using DevTools.Execution.External.Mcp.Registry;
using DevTools.Execution.Interfaces;
using DevTools.Execution.Models;
using DevTools.Execution.Providers;
using DevTools.Execution.Providers.CSharp;
using DevTools.Execution.Providers.Dotnet;
using DevTools.Execution.Providers.FSharp;
using DevTools.Execution.Providers.IronPython;
using DevTools.Execution.Providers.Python;
using DevTools.Execution.Services;
using DevTools.Mcp.Core.Catalog;
using DevTools.Mcp.Core.Sessions;
using DevTools.Mcp.Hosting;
using DevTools.Mcp.Providers;
using DevTools.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;

namespace DevTools.Execution;

/// <summary>
/// Shared execution registrations for <see cref="IServiceCollection"/> (same layering as host apps wiring inside <c>ConfigureServices</c>).
/// Host-specific adapters (<see cref="IHostContextExecutor"/>, <see cref="ICommandDiscovery"/>, …) belong in the add-in.
/// </summary>
public static class ExecutionExtensions
{
    /// <summary>
    /// Registers execution orchestration, script/assembly providers, MCP registry, and in-proc pipe server.
    /// From the add-in host: after registering bridges/adapters on <see cref="HostApplicationBuilder.Services"/>, call <c>services.AddExecutionServices()</c>.
    /// In-host testing (NUnit, TUnit, MSTest) is registered separately via <c>AddTestingHostServices()</c> from <c>DevTools.Testing.Host</c>.
    /// </summary>
    public static IServiceCollection AddExecutionServices(
        this IServiceCollection services,
        bool registerDefaultScriptProvider = true)
    {
        services.TryAddSingleton<ITelemetry, NoOpTelemetry>();

        services.AddKeyedSingleton<PyEnvironmentProvider, PixiEnvironmentProvider>(PythonBackend.Pixi);
        services.AddKeyedSingleton<PyEnvironmentProvider, UvEnvironmentProvider>(PythonBackend.Uv);
        services.AddKeyedSingleton<PyEnvironmentProvider, PipEnvironmentProvider>(PythonBackend.Pip);
        services.AddSingleton<DebugEndpoints>();
        services.AddSingleton<PythonInitializer>();
        services.AddSingleton<IronPythonInitializer>();

        services.AddSingleton<NugetManager>();
        services.AddSingleton<NugetPackageStore>();
        services.AddSingleton<PackageVersionChecker>();
        services.AddSingleton<IPythonPackageStore, PixiPackageStore>();
        services.AddSingleton<IPythonPackageStore, UvPackageStore>();
        services.AddSingleton<IPythonPackageStore, PipPackageStore>();
        services.AddSingleton<FSharpDependencyResolver>();
        services.AddSingleton<FSharpExecutor>();
        services.AddSingleton<CSharpCompiler>();
        services.AddSingleton<CSharpCompilationCache>();
        services.AddSingleton<FSharpCompilationCache>();
        services.AddSingleton<ScriptExecutionStrategyFactory>();
        services.TryAddSingleton<IScriptExecutionStrategyFactory>(
            sp => sp.GetRequiredService<ScriptExecutionStrategyFactory>());

        services.AddSingleton<ITreeStateManager, TreeStateManager>();
        services.AddSingleton<IFileWatcherService, FileWatcherService>();
        services.AddSingleton<IExecutionOrchestrator, ExecutionOrchestrator>();
        services.AddSingleton<IPackageService, PackageService>();

        services.AddSingleton<IExecutionProvider, AssemblyExecutionProvider>();
        services.AddKeyedSingleton<IExecutionProvider, AssemblyExecutionProvider>(ContainerMode.Assembly);

        if (registerDefaultScriptProvider)
        {
            services.AddSingleton<IExecutionProvider, ScriptExecutionProvider>();
            services.AddKeyedSingleton<IExecutionProvider, ScriptExecutionProvider>(ContainerMode.Script);
        }

        services.AddSingleton<McpConnectTracker>();
        services.AddSingleton<IConnectTracker>(sp => sp.GetRequiredService<McpConnectTracker>());
        services.AddSingleton<IMcpExecutionTracker, McpExecutionTracker>();
        services.AddSingleton<IBridgeRequestHandler, InstanceRequestHandler>();
        services.AddSingleton<PytestDependencyService>();
        services.AddSingleton<PytestExecutionService>();
        services.AddSingleton<IpyTestExecutionService>();
        services.AddSingleton<IBridgeRequestHandler, PytestRequestHandler>();
        services.AddSingleton<IBridgeRequestHandler, IpyTestRequestHandler>();

        services.AddMcp();
        services.AddMcpCatalog();
        services.AddSingleton<PythonMcpRegistryProvider>();
        services.AddSingleton<IRegistryProvider>(sp => sp.GetRequiredService<PythonMcpRegistryProvider>());
        services.AddSingleton<IBuiltInMcpTool, CSharpCodeTool>();
        services.AddSingleton<IBuiltInMcpTool, RunCommandTool>();
        services.AddSingleton<IBuiltInMcpTool, AddToolsTool>();
        services.AddSingleton<IBuiltInMcpTool, PythonCodeTool>();
        services.AddSingleton<IBuiltInMcpTool>(sp =>
            new OpenDocumentTool(sp.GetService<IDocumentBridge>() ?? NullDocumentBridge.Instance));
        services.AddSingleton<IBuiltInMcpTool>(sp =>
            new CloseDocumentTool(sp.GetService<IDocumentBridge>() ?? NullDocumentBridge.Instance));
        services.AddSingleton<McpAssemblyContextManager>();
        services.AddSingleton<DotnetMethodResolver>();
        services.AddSingleton<IMcpSource, DotnetSource>();
        services.AddSingleton<IMcpSource, PythonSource>();
        services.AddSingleton<IMcpSource, BuiltInSource>();
        services.AddSingleton<IConfigureOptions<McpServerOptions>, McpCallFilter>();
        services.AddSingleton<DevToolsPipeServer>();
        services.AddHostedService(sp => sp.GetRequiredService<DevToolsPipeServer>());
        return services;
    }
}

using CommunityToolkit.Mvvm.Messaging;
using DevTools.AssemblyIsolation;
using DevTools.Execution;
using DevTools.Execution.Interfaces;
using DevTools.Execution.Providers;
using DevTools.Hosting;
using DevTools.Logging;
using DevTools.Logging.Abstractions;
using DevTools.Mcp.Hosting;
using DevTools.Mcp.Providers;
using DevTools.Mcp.Revit.Resources;
using DevTools.Presentation;
using DevTools.Presentation.Interfaces;
using DevTools.Settings;
using DevTools.Telemetry;
using DevTools.Testing.Abstractions.Runtime;
using DevTools.Testing.Host;
using DevTools.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RevitDevTool.Adapters;
using RevitDevTool.Bridges;
using RevitDevTool.Controllers;
using RevitDevTool.Core.Execution;
using RevitDevTool.Execution;
using RevitDevTool.Logging;
using RevitDevTool.Logging.Enrichers;
using RevitDevTool.Settings;
using RevitDevTool.Tools.CommandBrowser;
using RevitDevTool.Tools.CommandBrowser.Services;
using RevitDevTool.Tools.CommandBrowser.ViewModels;
using RevitDevTool.Tools.ElementFinder;
using RevitDevTool.Tools.Helpers;
using RevitDevTool.View;
using RevitDevTool.View.Settings.Visualization;
using RevitDevTool.ViewModel.Settings.Visualization;
using RevitDevTool.Visualization.Server;
using ZLogger.Scintilla.Public;

namespace RevitDevTool.Composition;

internal static class RevitServiceRegistration
{
    extension(HostApplicationBuilder builder)
    {
        internal HostApplicationBuilder AddSettingServices(string contentRoot)
        {
            var services = builder.Services;
            services.AddSettingServices(contentRoot);
            services.AddSingleton<SettingsService>();
            services.AddSingleton<IRevitSettingsService>(sp => sp.GetRequiredService<SettingsService>());
            services.AddSingleton<ISettingsService>(sp => sp.GetRequiredService<SettingsService>());
            return builder;
        }

        internal HostApplicationBuilder AddLoggingServices(Action<ScintillaOptions>? configureMonitor = null)
        {
            builder.AddLoggingProvider();
            builder.AddMonitorLogging(configureMonitor);
            builder.Logging.AddFilter("ModelContextProtocol", LogLevel.Warning);
#if RELEASE
        builder.Logging.SuppressHostingFrameworkLogs();
#endif

            var services = builder.Services;
            services.AddSingleton<LoggingService>();
            services.AddSingleton<ILoggingService>(sp => sp.GetRequiredService<LoggingService>());
            services.AddSingleton<IHostIdlingBridge, RevitIdlingBridge>();
            services.AddSingleton<ILogEnricherProvider, RevitLogEnricherProvider>();

            return builder;
        }

        internal HostApplicationBuilder AddApplicationServices()
        {
            var services = builder.Services;

            services.AddHostedService<HostBackgroundController>();
            services.AddSingleton<IHostAppInfo, RevitHostAppInfo>();
            services.AddTelemetryService(
                AppVersion.Current,
                sp => sp.GetRequiredService<IRevitSettingsService>().GeneralConfig.EnableTelemetry);
            services.AddSingleton<IContextEnricher>(sp =>
            {
                var settings = sp.GetRequiredService<IRevitSettingsService>();
                return new RevitContextProvider(settings.RevitEnrichers);
            });
            services.AddSingleton<PanelController>();

            services.AddSingleton<IMessenger>(WeakReferenceMessenger.Default);
            services.AddSingleton<MainPage>();
            services.AddTransient<MainWindow>();
            services.AddPresentationServices();

            services.AddSingleton<IVisualizationBridge, RevitVisualizationBridge>();

            // Servers
            services.AddSingleton<BoundingBoxVisualizationServer>();
            services.AddSingleton<FaceVisualizationServer>();
            services.AddSingleton<PlaneVisualizationServer>();
            services.AddSingleton<MeshVisualizationServer>();
            services.AddSingleton<PolylineVisualizationServer>();
            services.AddSingleton<SolidVisualizationServer>();
            services.AddSingleton<XyzVisualizationServer>();

            // ViewModels
            services.AddSingleton<BoundingBoxVisualizationViewModel>();
            services.AddSingleton<FaceVisualizationViewModel>();
            services.AddSingleton<MeshVisualizationViewModel>();
            services.AddSingleton<PolylineVisualizationViewModel>();
            services.AddSingleton<SolidVisualizationViewModel>();
            services.AddSingleton<XyzVisualizationViewModel>();

            // Views
            services.AddTransient<BoundingBoxVisualizationSettingsView>();
            services.AddTransient<FaceVisualizationSettingsView>();
            services.AddTransient<MeshVisualizationSettingsView>();
            services.AddTransient<PolylineVisualizationSettingsView>();
            services.AddTransient<SolidVisualizationSettingsView>();
            services.AddTransient<XyzVisualizationSettingsView>();

            // Command Browser + floating tools
            services.AddSingleton<RibbonSnoopService>();
            services.AddSingleton<CommandBrowserCache>();
            services.AddSingleton<CommandBrowserViewModel>();
            services.AddSingleton<CommandBrowserController>();
            services.AddSingleton<ToolWindowService>();
            services.AddSingleton<ElementFinderViewModel>();

            return builder;
        }

        internal HostApplicationBuilder AddExecutionServices()
        {
            var services = builder.Services;

            services.AddSingleton<IExecutionGuard, ExecutionGuard>();
            services.AddSingleton<RevitHostContextExecutor>();
            services.AddSingleton<IHostContextExecutor>(sp => sp.GetRequiredService<RevitHostContextExecutor>());
            services.AddSingleton<IHostTurns>(sp => sp.GetRequiredService<RevitHostContextExecutor>());
            services.AddSingleton<HostAssemblies, AddinHostAssemblies>();
            services.AddSingleton<ICommandRunner, RevitCommandRunner>();
            services.AddSingleton<ICommandDiscovery, RevitCommandDiscovery>();
            services.AddSingleton<ICompiledScriptBridge, RevitCompiledScriptBridge>();
            services.AddSingleton<IPythonBridge, RevitPythonBridge>();
            services.AddSingleton<IIronPythonBridge, RevitIronPythonBridge>();

            services.AddExecutionServices(registerDefaultScriptProvider: false);
            services.AddMcpAdapter();
            services.AddTestingHostServices();
            services.AddSingleton<IScriptExecutionStrategyFactory, RevitScriptExecutionStrategyFactory>();
            services.AddSingleton<IExecutionProvider, ScriptExecutionProvider>();
            services.AddKeyedSingleton<IExecutionProvider, ScriptExecutionProvider>(ContainerMode.Script);

            services.AddSingleton<IBuiltInMcpResource, RevitModelContext>();
            services.AddSingleton<IBuiltInMcpResource, RevitModelWarnings>();
            services.AddSingleton<IBuiltInMcpTool, DevTools.Mcp.Revit.Tools.NavigateHistoryTool>();
            services.AddSingleton<IBuiltInMcpTool, DevTools.Mcp.Revit.Tools.OpenDocumentTool>();
            services.AddSingleton<IBuiltInMcpTool, DevTools.Mcp.Revit.Tools.CloseDocumentTool>();
            services.AddSingleton<IBuiltInMcpTool, DevTools.Mcp.Revit.Tools.ViewScreenshotTool>();
            services.AddSingleton<IBuiltInMcpTool, DevTools.Mcp.Revit.Tools.FindElementsTool>();
            services.AddSingleton<IBuiltInMcpTool, DevTools.Mcp.Revit.Tools.FindCloudModelTool>();

            return builder;
        }
    }
}

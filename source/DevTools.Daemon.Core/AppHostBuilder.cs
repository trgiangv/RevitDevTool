using DevTools.Daemon.Core.Auth;
using DevTools.Daemon.Core.Control;
using DevTools.Daemon.Core.Logging;
using DevTools.Daemon.Core.Settings;
using DevTools.Daemon.Core.Tunnel;
using DevTools.Daemon.Core.Update;
using DevTools.FileMetadata.Acad;
using DevTools.FileMetadata.Core;
using DevTools.FileMetadata.Revit;
using DevTools.Hosting;
using DevTools.Hosting.Acad;
using DevTools.Hosting.Revit;
using DevTools.Mcp.Engine;
using DevTools.Mcp.Engine.Hosting;
using DevTools.Mcp.Engine.Hosts;
using DevTools.Update;
using DevTools.Update.Engine;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace DevTools.Daemon.Core;

public static class AppHostBuilder
{
    public static HostApplicationBuilder CreateDaemonBuilder()
    {
        var builder = CreateBuilder();
        FileLogging.Configure(builder.Logging, builder.Configuration);

        builder.Services.AddSingleton<ControlHandler>();
        builder.Services.AddHostedService<ControlHostedService>();
        builder.Services.AddSingleton<TunnelHostedService>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<TunnelHostedService>());
        builder.Services.AddSingleton<ITunnelStatusProvider>(sp => sp.GetRequiredService<TunnelHostedService>());
        builder.Services.AddHostedService<TunnelSessions>();
        AddUpdates(builder);
        builder.Services.AddSingleton(StartupRegistration.CurrentUserRun);

        return builder;
    }

    /// <summary>
    ///     Headless host for <c>--select</c>: the update engine without UI, scheduler, or pipes.
    /// </summary>
    public static IHost CreateUpdateHost()
    {
        var builder = CreateBuilder();
        FileLogging.Configure(builder.Logging, builder.Configuration);
        AddUpdates(builder);
        return builder.Build();
    }

    private static void AddUpdates(HostApplicationBuilder builder)
    {
        builder.Services.Configure<UpdateEngineOptions>(builder.Configuration.GetSection(UpdateEngineOptions.SectionName));
        builder.Services.AddUpdateEngine();
    }

    private static HostApplicationBuilder CreateBuilder()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory
        });

        builder.Configuration.AddJsonStream(
            typeof(AppHostBuilder).Assembly.GetManifestResourceStream("appsettings.json")!);
        builder.Configuration.AddJsonFile(
            UserSettings.FilePath, optional: true, reloadOnChange: true);

        builder.Services.Configure<AuthOptions>(
            builder.Configuration.GetSection(AuthOptions.SectionName));
        builder.Services.Configure<GatewayOptions>(
            builder.Configuration.GetSection(GatewayOptions.SectionName));
        builder.Services.Configure<UserSettings>(
            builder.Configuration.GetSection(UserSettings.SectionName));
        builder.Services.AddSingleton(sp => new UserSettingsStore(sp.GetRequiredService<IOptionsMonitor<UserSettings>>(), sp.GetRequiredService<IConfiguration>(), UserSettings.FilePath));
        builder.Services
            .AddFileMetadataReaders()
            .AddRevitFileMetadataReader()
            .AddAcadFileMetadataReader();
        builder.Services.AddMcp();
        builder.Services.AddSingleton<IAuthService, AuthService>();
        builder.Services.AddHostLaunchCore();
        builder.Services.AddRevitLaunch(RevitFileMetadataReader.TryReadRevitVersion);
        builder.Services.AddAcadLaunch();

        return builder;
    }
}

using DevTools.Daemon.Core;
using DevTools.Daemon.Desktop;
using DevTools.Daemon.Desktop.Updates;
using DevTools.Daemon.Desktop.ViewModels;
using DevTools.Daemon.Desktop.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DevTools.Daemon;

public sealed class DesktopHost
{
    public static IHost Create() => CreateBuilder().Build();

    internal static HostApplicationBuilder CreateBuilder()
    {
        var builder = AppHostBuilder.CreateDaemonBuilder();
        builder.Services.AddSingleton<UpdateTray>();
        builder.Services.AddSingleton<AppThemes>();
        builder.Services.AddSingleton<DesktopWindows>();
        builder.Services.AddSingleton<TrayMenu>();
        builder.Services.AddScoped<AccountViewModel>();
        builder.Services.AddScoped<ConnectionsViewModel>();
        builder.Services.AddScoped<UpdatesViewModel>();
        builder.Services.AddScoped<SettingsViewModel>();
        builder.Services.AddScoped<ShellViewModel>();
        return builder;
    }
}

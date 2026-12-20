using DevTools.Daemon.Core.Auth;
using DevTools.Daemon.Core.Tunnel;
using DevTools.Daemon.Desktop;
using DevTools.Daemon.Desktop.Updates;
using DevTools.Daemon.Desktop.ViewModels;
using DevTools.Mcp.Engine.Hosts;
using DevTools.Tests.Daemon;
using DevTools.Update.Releases;
using Microsoft.Extensions.DependencyInjection;

namespace DevTools.Daemon.Tests.Support;

internal static class Shells
{
    public static ShellViewModel Create(
        TempUserState state,
        IAuthService? auth = null,
        ITunnelStatusProvider? tunnel = null,
        IHostSessions? hosts = null,
        IChannelIndexSource? index = null)
    {
        auth ??= ServiceDoubles.CreateAuthService().Object;
        tunnel ??= ServiceDoubles.CreateTunnelStatus().Object;
        hosts ??= ServiceDoubles.CreateHostSessions().Object;
        var store = ServiceDoubles.CreateUserSettingsStore(state.SettingsPath);
        return new ShellViewModel(
            new AccountViewModel(auth, tunnel),
            new ConnectionsViewModel(hosts),
            UpdatesDoubles.Create(index),
            new SettingsViewModel(store, state.Startup, new AppThemes(store)));
    }

    public static AppThemes Themes(TempUserState state) => new(ServiceDoubles.CreateUserSettingsStore(state.SettingsPath));

    public static DesktopWindows Windows(TempUserState state, AppThemes themes, UpdateTray? updates = null)
    {
        var services = new ServiceCollection().AddScoped(_ => Create(state)).BuildServiceProvider();
        return new DesktopWindows(services.GetRequiredService<IServiceScopeFactory>(), themes, updates);
    }
}

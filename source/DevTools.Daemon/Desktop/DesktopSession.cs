using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using DevTools.Daemon.Core;
using DevTools.Daemon.Core.Control;
using DevTools.Daemon.Desktop.Updates;
using DevTools.Daemon.Desktop.Views;
using DevTools.Ipc;
using DevTools.Update.Engine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DevTools.Daemon.Desktop;

public sealed class DesktopSession(IClassicDesktopStyleApplicationLifetime lifetime) : IDisposable
{
    private IHost? _host;
    private SingleInstanceGuard? _guard;

    public async Task StartAsync()
    {
        var args = lifetime.Args ?? [];
        var background = args.Contains(IpcConstants.DaemonArgs.Background, StringComparer.OrdinalIgnoreCase);
        _guard = new SingleInstanceGuard();
        if (!_guard.IsFirstInstance)
        {
            if (!background) SingleInstanceGuard.RequestShow();
            Quit();
            return;
        }

        try
        {
            _host = DesktopHost.Create();
            var windows = Start(_host.Services);
            await _host.StartAsync().ConfigureAwait(true);
            if (args.Contains(IpcConstants.DaemonArgs.ShowUpdates, StringComparer.OrdinalIgnoreCase)) windows.ShowUpdates(check: false);
            else if (!background)
            {
                windows.ShowMain();
                _host.Services.GetRequiredService<UpdateTray>().ShowSetupIfNotConfigured(_host.Services.GetRequiredService<DaemonUpdater>());
            }
        }
        catch (Exception ex)
        {
            var message = new MessageWindow(AppConstants.StartupErrorTitle, ex.ToString());
            message.Closed += (_, _) => lifetime.Shutdown(1);
            message.Show();
        }
    }

    private DesktopWindows Start(IServiceProvider services)
    {
        services.GetRequiredService<AppThemes>().Start();
        var windows = services.GetRequiredService<DesktopWindows>();
        var tray = services.GetRequiredService<TrayMenu>();
        tray.QuitRequested += Quit;
        services.GetRequiredService<UpdateTray>().QuitRequested += Quit;
        tray.Start();
        _guard!.OnShowRequested(() => Dispatcher.UIThread.Post(windows.ShowMain));
        return windows;
    }

    private void Quit() => Dispatcher.UIThread.Post(() => lifetime.Shutdown());

    private Task StopHostAsync() => _host?.StopAsync(TimeSpan.FromSeconds(AppConstants.ShutdownTimeoutSeconds)) ?? Task.CompletedTask;

    public void Dispose()
    {
        try
        {
            using (_host)
                Task.Run(StopHostAsync).GetAwaiter().GetResult();
        }
        catch
        {
            // ignore
        }

        _guard?.Dispose();
    }
}

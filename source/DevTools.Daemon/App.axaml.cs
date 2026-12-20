using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using DevTools.Daemon.Desktop;

namespace DevTools.Daemon;

public partial class App : Application
{
    private DesktopSession? _session;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _session = new DesktopSession(desktop);
            desktop.Exit += (_, _) => _session.Dispose();
            _ = _session.StartAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }
}

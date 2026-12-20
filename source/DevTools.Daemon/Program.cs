using Avalonia;
using Avalonia.Controls;
using DevTools.Daemon.Core.Update;

namespace DevTools.Daemon;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (new DaemonStartup(args).Run() is { } exitCode)
            return exitCode;

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] });
}

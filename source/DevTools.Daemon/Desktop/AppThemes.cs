using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Styling;
using DevTools.Daemon.Core.Settings;
using DevTools.Settings.Configs;

namespace DevTools.Daemon.Desktop;

public sealed class AppThemes(UserSettingsStore settings)
{
    private const string LightIcon = "avares://DevTools.Daemon/Assets/Light.ico";
    private const string DarkIcon = "avares://DevTools.Daemon/Assets/Dark.ico";

    public event Action? Changed;

    public bool IsLight => Application.Current?.ActualThemeVariant != ThemeVariant.Dark;

    public void Start()
    {
        Apply(settings.Current.Theme);
        if (Application.Current is { } app)
            app.ActualThemeVariantChanged += (_, _) => Changed?.Invoke();
    }

    public WindowIcon Icon()
    {
        using var stream = AssetLoader.Open(new Uri(IsLight ? LightIcon : DarkIcon));
        return new WindowIcon(stream);
    }

    public static ThemeVariant VariantOf(AppTheme theme) => theme switch
    {
        AppTheme.Light => ThemeVariant.Light,
        AppTheme.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default
    };

    public void Apply(AppTheme theme)
    {
        if (Application.Current is { } app)
            app.RequestedThemeVariant = VariantOf(theme);
    }
}

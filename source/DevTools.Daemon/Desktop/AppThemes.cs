using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Styling;
using DevTools.Daemon.Core.Settings;
using DevTools.Settings.Configs;

namespace DevTools.Daemon.Desktop;

public sealed class AppThemes(UserSettingsStore settings)
{
    public event Action? Changed;

    public bool IsLight => Application.Current?.ActualThemeVariant != ThemeVariant.Dark;

    public void Start()
    {
        Apply(settings.Current.Theme);
        if (Application.Current is { } app)
            app.ActualThemeVariantChanged += (_, _) => Changed?.Invoke();
    }

    public WindowIcon Icon(bool update = false)
    {
        using var stream = AssetLoader.Open(new Uri($"avares://DevTools.Daemon/Assets/{(IsLight ? "Light" : "Dark")}{(update ? "Update" : "")}.ico"));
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

using CommunityToolkit.Mvvm.ComponentModel;
using DevTools.Daemon.Core.Control;
using DevTools.Daemon.Core.Settings;
using DevTools.Settings.Configs;

namespace DevTools.Daemon.Desktop.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly UserSettingsStore _settings;
    private readonly StartupRegistration _startup;
    private readonly AppThemes _themes;
    private bool _loading;

    [ObservableProperty]
    public partial bool AutoStartEnabled { get; set; }

    [ObservableProperty]
    public partial AppTheme Theme { get; set; }

    public IReadOnlyList<AppTheme> Themes { get; } = Enum.GetValues<AppTheme>();

    public SettingsViewModel(UserSettingsStore settings, StartupRegistration startup, AppThemes themes)
    {
        _settings = settings;
        _startup = startup;
        _themes = themes;
        _loading = true;
        Theme = settings.Current.Theme;
        _loading = false;
        ReloadAutoStart();
    }

    public void ReloadAutoStart()
    {
        _loading = true;
        AutoStartEnabled = _startup.IsEnabled;
        _loading = false;
    }

    partial void OnAutoStartEnabledChanged(bool value)
    {
        if (_loading)
            return;

        if (value)
            _startup.Enable();
        else
            _startup.Disable();

        _settings.Update(s => s.AutoStartEnabled = value);
    }

    partial void OnThemeChanged(AppTheme value)
    {
        if (_loading)
            return;

        _settings.Update(s => s.Theme = value);
        _themes.Apply(value);
    }
}

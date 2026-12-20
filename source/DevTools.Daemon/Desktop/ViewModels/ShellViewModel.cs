using CommunityToolkit.Mvvm.ComponentModel;
using DevTools.Daemon.Desktop.Updates;
using DevTools.Utilities;

namespace DevTools.Daemon.Desktop.ViewModels;

public partial class ShellViewModel(
    AccountViewModel account,
    ConnectionsViewModel connections,
    UpdatesViewModel updater,
    SettingsViewModel settings) : ObservableObject
{
    public const int UpdatesTabIndex = 2;

    [ObservableProperty]
    public partial int SelectedTabIndex { get; set; }

    public AccountViewModel Account { get; } = account;
    public ConnectionsViewModel Connections { get; } = connections;
    public SettingsViewModel Settings { get; } = settings;
    public UpdatesViewModel Updater { get; } = updater;
    public string Version { get; } = AppVersion.Current;

    public string Title { get; } = $"DevTools Daemon {AppVersion.Current}";

    partial void OnSelectedTabIndexChanged(int value)
    {
        switch (value)
        {
            case 1:
                Connections.Refresh();
                break;
            case 3:
                Settings.ReloadAutoStart();
                break;
            case UpdatesTabIndex:
                _ = Updater.LoadAsync();
                break;
        }
    }
}

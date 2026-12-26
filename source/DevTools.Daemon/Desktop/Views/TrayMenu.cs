using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using DevTools.Daemon.Core.Auth;
using DevTools.Daemon.Desktop.Updates;

namespace DevTools.Daemon.Desktop.Views;

public sealed partial class TrayMenu
{
    private const string Name = "DevTools Daemon";

    private readonly IAuthService _auth;
    private readonly DesktopWindows _windows;
    private readonly AppThemes _themes;
    private TrayIcon? _icon;

    public TrayMenu(IAuthService auth, DesktopWindows windows, AppThemes themes, UpdateTray? updates = null)
    {
        _auth = auth;
        _windows = windows;
        _themes = themes;
        Updates = updates;
        Menu = BuildMenu();
        _auth.StateChanged += (_, _) => Dispatcher.UIThread.Post(SyncAccount);
        if (updates is not null) updates.PropertyChanged += (_, _) => SyncUpdates();
        SyncUpdates();
    }

    public event Action? QuitRequested;

    public UpdateTray? Updates { get; }

    public NativeMenu Menu { get; }

    public NativeMenuItem UpdateItem { get; } = new();

    public string ToolTip => Updates?.Status ?? Name;

    public void Start()
    {
        _icon = new TrayIcon { ToolTipText = ToolTip, Icon = Icon(), Menu = Menu, IsVisible = true };
        _icon.Clicked += (_, _) => _windows.ShowMain();
        _themes.Changed += () => _icon.Icon = Icon();
        if (Application.Current is { } app)
            TrayIcon.SetIcons(app, [_icon]);
    }

    private NativeMenu BuildMenu()
    {
        UpdateItem.Command = Updates?.RunActionCommand;
        var menu = new NativeMenu
        {
            new NativeMenuItem("Sign In") { Command = SignInCommand },
            new NativeMenuItem("Sign Out") { Command = SignOutCommand },
            new NativeMenuItemSeparator(),
            UpdateItem,
            new NativeMenuItem("Check for updates") { Command = Updates?.CheckForUpdatesCommand },
            new NativeMenuItemSeparator(),
            new NativeMenuItem("Quit") { Command = QuitCommand }
        };
        return menu;
    }

    private WindowIcon Icon() => _themes.Icon(update: Updates?.Status is not null);

    private void SyncUpdates()
    {
        UpdateItem.Header = Updates?.ActionHeader ?? string.Empty;
        UpdateItem.IsVisible = Updates?.HasAction == true;
        if (_icon is null) return;

        _icon.ToolTipText = ToolTip;
        _icon.Icon = Icon();
    }

    private void SyncAccount()
    {
        SignInCommand.NotifyCanExecuteChanged();
        SignOutCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanSignIn))]
    private async Task SignInAsync()
    {
        try
        {
            var result = await _auth.SignInAsync().ConfigureAwait(true);
            if (!result.Success) DesktopWindows.ShowSignInFailed(result.Error);
        }
        catch (Exception ex)
        {
            DesktopWindows.ShowSignInFailed(ex.Message);
        }
    }

    private bool CanSignIn() => !_auth.IsAuthenticated;

    [RelayCommand(CanExecute = nameof(CanSignOut))]
    private async Task SignOutAsync()
    {
        await _auth.SignOutAsync().ConfigureAwait(true);
        SyncAccount();
    }

    private bool CanSignOut() => _auth.IsAuthenticated;

    [RelayCommand]
    private void Quit() => QuitRequested?.Invoke();
}

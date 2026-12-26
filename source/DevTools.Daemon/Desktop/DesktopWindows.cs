using Avalonia.Controls;
using DevTools.Daemon.Desktop.Updates;
using DevTools.Daemon.Desktop.ViewModels;
using DevTools.Daemon.Desktop.Views;
using DevTools.Update.Engine;
using Microsoft.Extensions.DependencyInjection;

namespace DevTools.Daemon.Desktop;

public sealed class DesktopWindows
{
    private const string SignInFailedTitle = "Sign In Failed";
    private const string SignInFailedMessage = "Sign in failed.";

    private readonly IServiceScopeFactory _scopes;
    private readonly AppThemes _themes;
    private IServiceScope? _scope;
    private NoticeWindow? _notice;

    public DesktopWindows(IServiceScopeFactory scopes, AppThemes themes, UpdateTray? updates = null)
    {
        _scopes = scopes;
        _themes = themes;
        if (updates is null) return;

        updates.NoticeRaised += ShowNotice;
        updates.ShowUpdatesRequested += ShowUpdates;
    }

    public MainWindow? Main { get; private set; }

    public ShellViewModel? Shell { get; private set; }

    public void ShowMain()
    {
        Main ??= Open();
        if (Main.WindowState == WindowState.Minimized) Main.WindowState = WindowState.Normal;
        Main.Show();
        Main.Activate();
    }

    public void ShowUpdates(bool check)
    {
        ShowMain();
        Shell!.SelectedTabIndex = ShellViewModel.UpdatesTabIndex;
        if (check) _ = Shell.Updater.CheckAfterLoadAsync();
    }

    public void ShowNotice(UpdateNotice notice)
    {
        if (Main is { IsActive: true }) return;

        _notice?.Close();
        _notice = new NoticeWindow(notice.Title, notice.Message, notice.Kind == UpdateNoticeKind.Failed);
        _notice.Show();
    }

    public static void ShowSignInFailed(string? message) => ShowMessage(SignInFailedTitle, message ?? SignInFailedMessage);

    public static void ShowMessage(string title, string message) => new MessageWindow(title, message).Show();

    private MainWindow Open()
    {
        _scope = _scopes.CreateScope();
        Shell = _scope.ServiceProvider.GetRequiredService<ShellViewModel>();
        Shell.Account.SignInFailed += ShowSignInFailed;
        var window = new MainWindow(Shell, _themes);
        window.Closed += (_, _) => Release();
        return window;
    }

    private void Release()
    {
        Main = null;
        Shell = null;
        _scope?.Dispose();
        _scope = null;
    }
}

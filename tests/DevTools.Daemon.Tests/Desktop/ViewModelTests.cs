using DevTools.Daemon.Core.Auth;
using DevTools.Daemon.Core.Settings;
using DevTools.Daemon.Core.Tunnel;
using DevTools.Daemon.Desktop;
using DevTools.Daemon.Desktop.ViewModels;
using DevTools.Daemon.Desktop.Views;
using DevTools.Daemon.Tests.Support;
using DevTools.Settings.Configs;
using DevTools.Tests.Daemon;
using Moq;
using System.Text.Json;

namespace DevTools.Daemon.Tests.Desktop;

[DoNotParallelize]
[TestClass]
public sealed class ViewModelTests
{
    private readonly TempUserState _state = new();

    [TestCleanup]
    public void DeleteUserState() => _state.Dispose();

    [TestMethod]
    public void Avatar_decodes_image_bytes()
    {
        HeadlessUi.Run(() =>
        {
            var png = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
            var image = AccountViewModel.CreateAvatar(png);
            Assert.IsNotNull(image);
            Assert.AreEqual(1, image.PixelSize.Width);
        });
    }

    [TestMethod]
    public void Avatar_bad_url_clears_image()
    {
        using var server = new RejectingServer();
        HeadlessUi.Run(() =>
        {
            var auth = ServiceDoubles.CreateAuthService(authenticated: true);
            auth.Setup(a => a.AvatarUrl).Returns($"http://127.0.0.1:{server.Port}/avatar.png");
            var state = Shells.Create(_state, auth.Object);
            Assert.IsNull(state.Account.AvatarImage);
        });
    }

    [TestMethod]
    public void Theme_change_persists()
    {
        var store = ServiceDoubles.CreateUserSettingsStore(_state.SettingsPath, new UserSettings { Theme = AppTheme.Light });
        HeadlessUi.Run(() => new SettingsViewModel(store, _state.Startup, new AppThemes(store)).Theme = AppTheme.Dark);

        var saved = JsonSerializer.Deserialize(File.ReadAllText(_state.SettingsPath), UserSettingsJsonContext.Default.DictionaryStringUserSettings);
        Assert.AreEqual(AppTheme.Dark, saved![UserSettings.SectionName].Theme);
    }

    [TestMethod]
    public void Auto_start_writes_registry()
    {
        var store = ServiceDoubles.CreateUserSettingsStore(_state.SettingsPath);
        var settings = new SettingsViewModel(store, _state.Startup, new AppThemes(store));

        settings.AutoStartEnabled = true;
        Assert.IsTrue(_state.Startup.IsEnabled);
        settings.AutoStartEnabled = false;
        Assert.IsFalse(_state.Startup.IsEnabled);
    }

    [TestMethod]
    public void Tunnel_status_follows_events()
    {
        HeadlessUi.Run(() =>
        {
            var auth = ServiceDoubles.CreateAuthService(authenticated: true);
            var tunnel = ServiceDoubles.CreateTunnelStatus(TunnelStatus.Connected);
            var state = Shells.Create(_state, auth.Object, tunnel.Object);

            Assert.IsTrue(state.Account.IsAuthenticated);
            Assert.AreEqual("Online", state.Account.Remote.Text);
            Assert.AreEqual("Test User", state.Account.DisplayName);

            tunnel.Raise(t => t.StatusChanged += null!, new object(), new TunnelStatusChangedArgs(TunnelStatus.Reconnecting));
            HeadlessUi.Flush();
            Assert.AreEqual(new Indicator("Connecting", Tone.Warning), state.Account.Remote);

            state.SelectedTabIndex = 1;
            state.SelectedTabIndex = 2;
        });
    }

    [TestMethod]
    public void Signed_out_remote_is_off()
    {
        HeadlessUi.Run(() =>
        {
            var state = Shells.Create(_state, ServiceDoubles.CreateAuthService(authenticated: false).Object);
            Assert.AreEqual(new Indicator("Off", Tone.Default), state.Account.Remote);
        });
    }

    [TestMethod]
    public void Sign_in_calls_auth()
    {
        var auth = ServiceDoubles.CreateAuthService();
        HeadlessUi.Run(() =>
        {
            var state = Shells.Create(_state, auth.Object);
            Assert.IsTrue(state.Account.SignInCommand.CanExecute(null));

            state.Account.SignInCommand.Execute(null);
            auth.Verify(a => a.SignInAsync(It.IsAny<CancellationToken>()), Times.Once);

            auth.Setup(a => a.IsAuthenticated).Returns(true);
            state.Account.IsAuthenticated = true;
            Assert.IsFalse(state.Account.SignInCommand.CanExecute(null));
        });
    }

    [TestMethod]
    public void Sign_in_stays_enabled_while_pending()
    {
        var signIn = new TaskCompletionSource<AuthResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var auth = ServiceDoubles.CreateAuthService();
        auth.Setup(a => a.SignInAsync(It.IsAny<CancellationToken>())).Returns(signIn.Task);

        try
        {
            HeadlessUi.Run(() =>
            {
                var state = Shells.Create(_state, auth.Object);
                state.Account.SignInCommand.Execute(null);

                Assert.IsTrue(state.Account.SignInCommand.CanExecute(null));
            });
        }
        finally
        {
            signIn.TrySetResult(new AuthResult(true));
        }
    }

    [TestMethod]
    public void Sign_in_failure_raises_message()
    {
        var auth = ServiceDoubles.CreateAuthService();
        auth.Setup(a => a.SignInAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new AuthResult(false, "Denied"));
        HeadlessUi.Run(async () =>
        {
            var state = Shells.Create(_state, auth.Object);
            var message = default(string);
            state.Account.SignInFailed += text => message = text;

            await state.Account.SignInCommand.ExecuteAsync(null);
            HeadlessUi.Flush();

            Assert.AreEqual("Denied", message);
        });
    }

    [TestMethod]
    public void Tray_sign_out_calls_auth()
    {
        var auth = ServiceDoubles.CreateAuthService(authenticated: true);
        HeadlessUi.Run(async () =>
        {
            var themes = Shells.Themes(_state);
            var tray = new TrayMenu(auth.Object, Shells.Windows(_state, themes), themes);

            await tray.SignOutCommand.ExecuteAsync(null);

            auth.Verify(a => a.SignOutAsync(), Times.Once);
        });
    }

    [TestMethod]
    public void Tray_sign_in_failure_shows_no_window()
    {
        var auth = ServiceDoubles.CreateAuthService();
        auth.Setup(a => a.SignInAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new AuthResult(false, "Denied"));
        HeadlessUi.Run(async () =>
        {
            var themes = Shells.Themes(_state);
            var windows = Shells.Windows(_state, themes);
            var tray = new TrayMenu(auth.Object, windows, themes);

            await tray.SignInCommand.ExecuteAsync(null);

            auth.Verify(a => a.SignInAsync(It.IsAny<CancellationToken>()), Times.Once);
            Assert.IsNull(windows.Shell);
        });
    }
}

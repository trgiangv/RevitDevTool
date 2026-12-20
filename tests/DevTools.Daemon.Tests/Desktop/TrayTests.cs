using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using DevTools.Daemon.Desktop;
using DevTools.Daemon.Desktop.Updates;
using DevTools.Daemon.Desktop.ViewModels;
using DevTools.Daemon.Tests.Support;
using DevTools.Settings.Configs;
using DevTools.Tests.Daemon;
using DevTools.Update;
using DevTools.Update.Engine;
using DevTools.Update.Releases;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace DevTools.Daemon.Tests.Desktop;

[DoNotParallelize]
[TestClass]
public sealed class TrayTests
{
    private readonly TempUserState _state = new();

    [TestCleanup]
    public void DeleteUserState() => _state.Dispose();

    [TestMethod]
    public void Menu_lists_items()
    {
        HeadlessUi.Run(() =>
        {
            var tray = Tray(out _);

            var headers = tray.Menu.Items.OfType<Avalonia.Controls.NativeMenuItem>().Where(item => item is not Avalonia.Controls.NativeMenuItemSeparator).Select(item => item.Header).ToArray();

            CollectionAssert.AreEqual(new[] { "Sign In", "Sign Out", "", "Check for updates", "Quit" }, headers);
            Assert.IsFalse(tray.UpdateItem.IsVisible);
            Assert.IsTrue(tray.SignInCommand.CanExecute(null));
            Assert.IsFalse(tray.SignOutCommand.CanExecute(null));
        });
    }

    [TestMethod]
    public void Quit_raises_request()
    {
        HeadlessUi.Run(() =>
        {
            var tray = Tray(out _);
            var asked = false;
            tray.QuitRequested += () => asked = true;

            tray.QuitCommand.Execute(null);

            Assert.IsTrue(asked);
        });
    }

    [TestMethod]
    public void Update_item_follows_notice()
    {
        HeadlessUi.Run(() =>
        {
            var tray = Tray(out var updates);

            updates.Notify(new UpdateNotice(UpdateNoticeKind.Available, "Update available", "RevitDevTool 1.1.0", "1.1.0"));
            HeadlessUi.Flush();

            Assert.IsTrue(tray.UpdateItem.IsVisible);
            Assert.AreEqual("Install update 1.1.0", tray.UpdateItem.Header);
        });
    }

    [TestMethod]
    public void Apply_now_leaves_ui_free()
    {
        var daemon = new SlowDaemon();
        HeadlessUi.Run(async () =>
        {
            var updates = Updates(daemon);
            updates.Notify(new UpdateNotice(UpdateNoticeKind.DaemonPending, "Restart", "Restart to install", "2.0.0"));
            HeadlessUi.Flush();
            var uiThread = Environment.CurrentManagedThreadId;

            var run = updates.RunActionCommand.ExecuteAsync(null);
            Assert.IsFalse(run.IsCompleted);
            daemon.Release.Set();
            await run;

            Assert.AreNotEqual(uiThread, daemon.ThreadId);
            Assert.IsTrue(updates.HasAction);
        });
    }

    [TestMethod]
    public void Theme_follows_setting()
    {
        HeadlessUi.Run(() =>
        {
            var store = ServiceDoubles.CreateUserSettingsStore(_state.SettingsPath);
            var themes = new AppThemes(store);
            var settings = new SettingsViewModel(store, _state.Startup, themes);
            var changed = 0;
            themes.Changed += () => changed++;
            themes.Start();

            settings.Theme = AppTheme.Dark;
            var app = Application.Current!;
            Assert.AreEqual(ThemeVariant.Dark, app.ActualThemeVariant);
            Assert.IsFalse(themes.IsLight);
            Assert.IsTrue(app.TryGetResource("PrimaryTextColor", ThemeVariant.Dark, out var dark));

            settings.Theme = AppTheme.Light;
            Assert.AreEqual(ThemeVariant.Light, app.ActualThemeVariant);
            Assert.IsTrue(app.TryGetResource("PrimaryTextColor", ThemeVariant.Light, out var light));
            Assert.AreNotEqual(dark, light);
            Assert.IsTrue(changed >= 2);
            Assert.IsNotNull(themes.Icon());

            app.RequestedThemeVariant = AppThemes.VariantOf(AppTheme.Auto);
        });
    }

    private TrayMenu Tray(out UpdateTray updates)
    {
        var themes = Shells.Themes(_state);
        updates = Updates(UpdatesDoubles.Daemon());
        return new TrayMenu(ServiceDoubles.CreateAuthService().Object, Shells.Windows(_state, themes, updates), themes, updates);
    }

    private static UpdateTray Updates(DaemonUpdater daemon)
    {
        var engine = UpdatesDoubles.CreateEngine(daemon);
        var scheduler = new UpdateScheduler(engine, Options.Create(new UpdateEngineOptions()), NullLogger<UpdateScheduler>.Instance);
        return new UpdateTray(engine, scheduler, NullLogger<UpdateTray>.Instance);
    }

    private sealed class SlowDaemon() : DaemonUpdater(new ReleaseReader(new HttpClient(), new ReleaseSignature(null)), new McpShutdown(() => [], TimeSpan.Zero))
    {
        public ManualResetEventSlim Release { get; } = new();

        public int ThreadId { get; private set; }

        public override void ApplyNow()
        {
            ThreadId = Environment.CurrentManagedThreadId;
            Release.Wait(TimeSpan.FromSeconds(10));
        }
    }
}

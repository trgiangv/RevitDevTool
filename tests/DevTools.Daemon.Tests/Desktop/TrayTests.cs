using Avalonia;
using Avalonia.Styling;
using DevTools.Daemon.Desktop;
using DevTools.Daemon.Desktop.Updates;
using DevTools.Daemon.Desktop.ViewModels;
using DevTools.Daemon.Desktop.Views;
using DevTools.Daemon.Tests.Support;
using DevTools.Settings.Configs;
using DevTools.Tests.Daemon;
using DevTools.Update;
using DevTools.Update.Engine;
using DevTools.Update.Installations;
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
    public void Tooltip_names_waiting_host()
    {
        HeadlessUi.Run(() =>
        {
            var engine = UpdatesDoubles.CreateEngine(UpdatesDoubles.Daemon());
            engine.Store.Save(new Installation { Payloads = [Pending("2026")] });
            var updates = Updates(engine);
            var themes = Shells.Themes(_state);
            var tray = new TrayMenu(ServiceDoubles.CreateAuthService().Object, Shells.Windows(_state, themes, updates), themes, updates);
            HeadlessUi.Flush();
            Assert.AreEqual("Waiting for Revit 2026", tray.ToolTip);

            engine.Store.Save(new Installation { Payloads = [Pending("2026"), Pending("2025")] });
            HeadlessUi.Flush();
            Assert.AreEqual("Waiting for 2 hosts", tray.ToolTip);

            engine.Store.Save(new Installation());
            HeadlessUi.Flush();
            Assert.AreEqual("DevTools Daemon", tray.ToolTip);
        });
    }

    [TestMethod]
    public void Quiet_notice_shows_no_card()
    {
        HeadlessUi.Run(() =>
        {
            var updates = Updates(UpdatesDoubles.Daemon());
            var shown = new List<UpdateNoticeKind>();
            updates.NoticeRaised += notice => shown.Add(notice.Kind);

            updates.Notify(new UpdateNotice(UpdateNoticeKind.Failed, "Update failed", "1.1.0", "1.1.0"));
            updates.Notify(new UpdateNotice(UpdateNoticeKind.Applied, "Update installed", "1.1.1", "1.1.1", Quiet: true));
            HeadlessUi.Flush();

            Assert.AreSequenceEqual(new[] { UpdateNoticeKind.Failed }, shown);
            Assert.IsNull(updates.Status);
        });
    }

    [TestMethod]
    public void Update_icons_load()
    {
        HeadlessUi.Run(() =>
        {
            var themes = Shells.Themes(_state);
            foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
            {
                themes.Apply(theme);
                Assert.IsNotNull(themes.Icon(update: true));
            }

            themes.Apply(AppTheme.Auto);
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

    private static InstalledPayload Pending(string year) => new() { Platform = "Revit", HostVersion = year, Version = "1.0.0", PendingVersion = "1.1.0" };

    private static UpdateTray Updates(DaemonUpdater daemon) => Updates(UpdatesDoubles.CreateEngine(daemon));

    private static UpdateTray Updates(UpdateEngine engine)
    {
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

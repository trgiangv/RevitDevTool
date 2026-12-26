using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using DevTools.Daemon.Desktop;
using DevTools.Daemon.Desktop.Updates;
using DevTools.Daemon.Desktop.ViewModels;
using DevTools.Daemon.Desktop.Views;
using DevTools.Daemon.Tests.Support;
using DevTools.Mcp.Engine.Hosts;
using DevTools.Settings.Configs;
using DevTools.Tests.Daemon;
using DevTools.Update.Apply;
using DevTools.Update.Autodesk;
using DevTools.Update.Engine;
using DevTools.Update.Releases;
using DevTools.Utilities;
using HandyControl.Controls;
using Moq;
using System.Diagnostics;

namespace DevTools.Daemon.Tests.Desktop;

[DoNotParallelize]
[TestClass]
public sealed class ViewTests
{
    private readonly TempUserState _state = new();

    [TestCleanup]
    public void DeleteUserState() => _state.Dispose();

    [TestMethod]
    public void Main_window_opens()
    {
        HeadlessUi.Run(() =>
        {
            var window = Open(Shells.Create(_state));

            Assert.AreEqual($"DevTools Daemon {AppVersion.Current}", window.Title);
            Assert.AreEqual(400, window.Width);
            Assert.AreEqual(400, window.Height);
            Assert.AreEqual(400, window.MinWidth);
            Assert.AreEqual(300, window.MinHeight);
            Assert.IsNotNull(window.Icon);
            foreach (var id in new[] { "MainTabs", "AccountTab", "ConnectionsTab", "UpdatesTab", "SettingsTab" })
                HeadlessUi.Find<Control>(window, id);
            window.Close();
        });
    }

    [TestMethod]
    public void Tabs_have_icons()
    {
        HeadlessUi.Run(() =>
        {
            var window = Open(Shells.Create(_state));

            foreach (var id in new[] { "AccountTab", "ConnectionsTab", "UpdatesTab", "SettingsTab" })
                Assert.IsTrue(HeadlessUi.Find<TabItem>(window, id).GetVisualDescendants().OfType<PathIcon>().Any(icon => icon.Data is not null), id);
            window.Close();
        });
    }

    [TestMethod]
    public void Connections_tab_counts_hosts()
    {
        HeadlessUi.Run(() =>
        {
            var hosts = ServiceDoubles.CreateHostSessions([ServiceDoubles.CreateCatalogEntry("Revit", "2026", 4242)]);
            var window = Open(Shells.Create(_state, hosts: hosts.Object));

            var count = HeadlessUi.Find<Label>(window, "ConnectionsCount");
            Assert.IsTrue(count.IsVisible);
            Assert.AreEqual(1, count.Content);
            window.Close();
        });
    }

    [TestMethod]
    public void Connections_tab_hides_zero()
    {
        HeadlessUi.Run(() =>
        {
            var window = Open(Shells.Create(_state));

            Assert.IsFalse(HeadlessUi.Find<Label>(window, "ConnectionsCount").IsVisible);
            window.Close();
        });
    }

    [TestMethod]
    public void Progress_keeps_row_layout()
    {
        HeadlessUi.Run(async () =>
        {
            var state = Shells.Create(_state);
            var window = Open(state);
            await Select(state, ShellViewModel.UpdatesTabIndex);
            var list = HeadlessUi.Find<ItemsControl>(window, "TargetList");
            var item = list.ContainerFromIndex(0)!;
            var before = item.Bounds;

            state.Updater.Rows[0].Show(new PayloadProgress(state.Updater.Rows[0].Component.Target, PayloadStage.Downloading, 40));
            HeadlessUi.Flush();

            Assert.IsTrue(item.GetVisualDescendants().OfType<ProgressBar>().Single().IsEffectivelyVisible);
            Assert.AreEqual(before, item.Bounds);
            Assert.IsTrue(item.Bounds.Width <= list.Bounds.Width, $"The row is {item.Bounds.Width} wide in a list of {list.Bounds.Width}.");
            window.Close();
        });
    }

    [TestMethod]
    public void Interactive_controls_have_ids()
    {
        HeadlessUi.Run(async () =>
        {
            var state = Shells.Create(_state);
            var window = Open(state);
            var missing = new List<string>();
            for (var tab = 0; tab < 4; tab++)
            {
                await Select(state, tab);
                missing.AddRange(window.GetLogicalDescendants().OfType<Control>()
                    .Where(control => control is Button or ToggleButton or ComboBox or ListBox or TabItem or TabControl)
                    .Where(control => string.IsNullOrEmpty(AutomationProperties.GetAutomationId(control)))
                    .Select(control => $"{control.GetType().Name} on tab {tab}"));
            }

            window.Close();
            Assert.AreEqual(string.Empty, string.Join(", ", missing));
        });
    }

    [TestMethod]
    public void Account_shows_profile_and_device()
    {
        HeadlessUi.Run(() =>
        {
            var auth = ServiceDoubles.CreateAuthService(authenticated: true);
            var window = Open(Shells.Create(_state, auth.Object, ServiceDoubles.CreateTunnelStatus(Core.Tunnel.TunnelStatus.Connected).Object));

            Assert.AreEqual("Test User", HeadlessUi.Find<TextBlock>(window, "DisplayNameText").Text);
            Assert.AreEqual("user@example.com", HeadlessUi.Find<TextBlock>(window, "EmailText").Text);
            Assert.AreEqual(DeviceMetadata.Collect().MachineName, HeadlessUi.Find<TextBlock>(window, "DeviceNameText").Text);
            Assert.IsFalse(HeadlessUi.Find<Button>(window, "SignInButton").IsEffectivelyVisible);
            window.Close();
        });
    }

    [TestMethod]
    [DataRow(Core.Tunnel.TunnelStatus.Connected, "Online")]
    [DataRow(Core.Tunnel.TunnelStatus.Connecting, "Connecting")]
    [DataRow(Core.Tunnel.TunnelStatus.Incompatible, "Error")]
    [DataRow(Core.Tunnel.TunnelStatus.Disconnected, "Off")]
    public void Remote_label_shows_tunnel_state(Core.Tunnel.TunnelStatus status, string word)
    {
        HeadlessUi.Run(() =>
        {
            var auth = ServiceDoubles.CreateAuthService(authenticated: true);
            var window = Open(Shells.Create(_state, auth.Object, ServiceDoubles.CreateTunnelStatus(status).Object));

            var label = HeadlessUi.Find<Label>(window, "RemoteLabel");
            Assert.AreEqual(word, label.Content);
            Assert.IsNotNull(label.Theme);
            window.Close();
        });
    }

    [TestMethod]
    public void Signed_out_shows_sign_in_only()
    {
        HeadlessUi.Run(() =>
        {
            var window = Open(Shells.Create(_state));

            Assert.IsTrue(HeadlessUi.Find<Button>(window, "SignInButton").IsEffectivelyVisible);
            Assert.IsFalse(HeadlessUi.Find<TextBlock>(window, "DisplayNameText").IsEffectivelyVisible);
            Assert.AreEqual("Off", HeadlessUi.Find<Label>(window, "RemoteLabel").Content);
            window.Close();
        });
    }
    [TestMethod]
    public void Sign_in_button_runs_command()
    {
        var auth = ServiceDoubles.CreateAuthService();
        HeadlessUi.Run(() =>
        {
            var window = Open(Shells.Create(_state, auth.Object));

            HeadlessUi.Invoke(HeadlessUi.Find<Button>(window, "SignInButton"));

            auth.Verify(a => a.SignInAsync(It.IsAny<CancellationToken>()), Times.Once);
            window.Close();
        });
    }

    [TestMethod]
    public void Connections_tab_lists_rows()
    {
        HeadlessUi.Run(() =>
        {
            var hosts = ServiceDoubles.CreateHostSessions([ServiceDoubles.CreateCatalogEntry("Revit", "2026", 4242)]);
            var state = Shells.Create(_state, hosts: hosts.Object);
            var window = Open(state);
            state.SelectedTabIndex = 1;
            HeadlessUi.Flush();

            var list = HeadlessUi.Find<ItemsControl>(window, "HostList");
            Assert.AreEqual(1, list.ItemCount);
            Assert.IsTrue(window.GetLogicalDescendants().OfType<TextBlock>().Any(text => text.Text == "4242"));
            Assert.IsTrue(window.GetVisualDescendants().OfType<Label>().Any(label => Equals(label.Content, "Connected")));
            window.Close();
        });
    }

    [TestMethod]
    public void Updates_tab_binds_rows_and_policy()
    {
        HeadlessUi.Run(async () =>
        {
            var state = Shells.Create(_state);
            var window = Open(state);
            await Select(state, 2);

            Assert.AreEqual(1, HeadlessUi.Find<ItemsControl>(window, "TargetList").ItemCount);
            var check = HeadlessUi.Find<CheckBox>(window, "TargetCheck");
            HeadlessUi.Toggle(check);
            Assert.IsTrue(state.Updater.Rows[0].IsSelected);
            Assert.IsTrue(window.GetLogicalDescendants().OfType<TextBlock>().Any(text => text.Text == "RevitDevTool 2026 <Not installed>"));
            Assert.AreEqual(state.Updater.Daemon, HeadlessUi.Find<TextBlock>(window, "DaemonVersionText").Text);
            Assert.AreEqual(state.Updater.AutoUpdate, HeadlessUi.Find<CheckBox>(window, "AutoUpdateBox").IsChecked);
            HeadlessUi.Find<Button>(window, "CheckUpdatesButton");
            HeadlessUi.Find<ToggleButton>(window, "InstallButton");
            window.Close();
        });
    }

    [TestMethod]
    public void Updates_tab_loads_off_the_ui_thread()
    {
        var threads = new List<int>();
        var index = new Mock<IChannelIndexSource>();
        index.Setup(source => source.GetAsync(It.IsAny<CancellationToken>())).Returns(() =>
        {
            threads.Add(Environment.CurrentManagedThreadId);
            Thread.Sleep(400);
            return Task.FromResult(new ChannelIndex());
        });
        HeadlessUi.Run(async () =>
        {
            var state = Shells.Create(_state, index: index.Object);
            var window = Open(state);
            var uiThread = Environment.CurrentManagedThreadId;
            var watch = Stopwatch.StartNew();

            state.SelectedTabIndex = ShellViewModel.UpdatesTabIndex;
            HeadlessUi.Flush();

            Assert.IsTrue(watch.ElapsedMilliseconds < 200, $"Opening the tab took {watch.ElapsedMilliseconds} ms.");
            Assert.IsTrue(HeadlessUi.Find<LoadingLine>(window, "UpdatesLoading").IsEffectivelyVisible);
            Assert.IsFalse(HeadlessUi.Find<ItemsControl>(window, "TargetList").IsEffectivelyVisible);
            Assert.AreEqual("Checking", HeadlessUi.Find<Label>(window, "UpdateStatusLabel").Content);

            while (state.Updater.IsBusy)
                await Task.Delay(10);
            HeadlessUi.Flush();

            Assert.IsFalse(HeadlessUi.Find<LoadingLine>(window, "UpdatesLoading").IsEffectivelyVisible);
            Assert.IsTrue(HeadlessUi.Find<ItemsControl>(window, "TargetList").IsEffectivelyVisible);
            Assert.AreEqual("Up to date", HeadlessUi.Find<Label>(window, "UpdateStatusLabel").Content);
            Assert.IsNotEmpty(threads);
            Assert.DoesNotContain(uiThread, threads);
            window.Close();
        });
    }

    [TestMethod]
    public void Settings_tab_binds_and_toggles()
    {
        HeadlessUi.Run(() =>
        {
            var state = Shells.Create(_state);
            var window = Open(state);
            state.SelectedTabIndex = 3;
            HeadlessUi.Flush();

            Assert.AreEqual(state.Settings.Theme, HeadlessUi.Find<ComboBox>(window, "ThemeBox").SelectedItem);
            Assert.AreEqual($"Version {AppVersion.Current}", HeadlessUi.Find<TextBlock>(window, "VersionText").Text);
            Assert.AreEqual("Start at login", HeadlessUi.Find<CheckBox>(window, "AutoStartBox").Content);
            HeadlessUi.Find<ComboBox>(window, "ThemeBox").SelectedItem = AppTheme.Dark;
            Assert.AreEqual(AppTheme.Dark, state.Settings.Theme);

            HeadlessUi.Toggle(HeadlessUi.Find<CheckBox>(window, "AutoStartBox"));
            Assert.IsTrue(_state.Startup.IsEnabled);
            window.Close();
        });
    }

    [TestMethod]
    public void Closing_main_window_releases_it()
    {
        HeadlessUi.Run(() =>
        {
            var windows = Shells.Windows(_state, Shells.Themes(_state));

            windows.ShowMain();
            var first = windows.Main;
            Assert.IsNotNull(first);
            Assert.IsTrue(first.IsVisible);

            first.Close();
            Assert.IsNull(windows.Main);

            windows.ShowMain();
            Assert.AreNotSame(first, windows.Main);
            windows.Main!.Close();
        });
    }

    [TestMethod]
    public void Show_updates_selects_tab()
    {
        HeadlessUi.Run(() =>
        {
            var windows = Shells.Windows(_state, Shells.Themes(_state));

            windows.ShowUpdates(check: false);

            Assert.AreEqual(ShellViewModel.UpdatesTabIndex, windows.Shell!.SelectedTabIndex);
            Assert.IsTrue(windows.Main!.IsVisible);
            windows.Main.Close();
        });
    }

    [TestMethod]
    public void Message_window_closes_on_ok()
    {
        HeadlessUi.Run(() =>
        {
            var window = new MessageWindow("Sign In Failed", "Denied");
            window.Show();

            Assert.AreEqual("Sign In Failed", window.Title);
            Assert.AreEqual("Denied", HeadlessUi.Find<SelectableTextBlock>(window, "MessageText").Text);
            HeadlessUi.Invoke(HeadlessUi.Find<Button>(window, "MessageOkButton"));
            Assert.IsFalse(window.IsVisible);
        });
    }

    [TestMethod]
    public void Notice_window_shows_text()
    {
        HeadlessUi.Run(() =>
        {
            var window = new NoticeWindow("Update available", "RevitDevTool 1.1.0", failed: false);
            window.Show();

            Assert.AreEqual("Update available", HeadlessUi.Find<TextBlock>(window, "NoticeTitleText").Text);
            Assert.AreEqual("RevitDevTool 1.1.0", HeadlessUi.Find<TextBlock>(window, "NoticeMessageText").Text);
            Assert.IsTrue(window.Topmost);
            Assert.IsFalse(window.ShowActivated);
            window.Close();
        });
    }

    private MainWindow Open(ShellViewModel state)
    {
        var themes = Shells.Themes(_state);
        var window = new MainWindow(state, themes);
        window.Show();
        HeadlessUi.Flush();
        return window;
    }

    private static async Task Select(ShellViewModel state, int tab)
    {
        state.SelectedTabIndex = tab;
        while (state.Updater.IsBusy)
            await Task.Delay(10);

        if (tab == ShellViewModel.UpdatesTabIndex)
            state.Updater.Rows.Add(Row());
        HeadlessUi.Flush();
    }

    private static TargetRow Row() =>
        new(new TargetOption(new AddinComponent(new AddinTarget("Revit", "2026"), "RevitDevTool 2026", "RevitDevTool.bundle", "Contents/2026/RevitDevTool.dll"), [], false, "1.0.0", null, "1.1.0"));
}

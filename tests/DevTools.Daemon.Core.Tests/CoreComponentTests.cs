using DevTools.Daemon.Core.Auth;
using DevTools.Daemon.Core.Control;
using DevTools.Daemon.Core.Logging;
using DevTools.Daemon.Core.Settings;
using DevTools.Ipc;
using DevTools.Settings.Configs;
using DevTools.Tests.Daemon;
using DevTools.Utilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.Text.Json;

namespace DevTools.Daemon.Core.Tests;

[TestClass]
public sealed class CoreComponentTests
{
    [TestMethod]
    public void SingleInstanceGuard_FirstInstanceIsUnique()
    {
        using var first = new SingleInstanceGuard();
        if (!first.IsFirstInstance)
            return;

        using var second = new SingleInstanceGuard();
        Assert.IsFalse(second.IsFirstInstance);
    }

    [TestMethod]
    public void SingleInstanceGuard_SecondStartAsksTheFirstToShow()
    {
        using var first = new SingleInstanceGuard();
        if (!first.IsFirstInstance)
            return;

        using var shown = new ManualResetEventSlim();
        first.OnShowRequested(shown.Set);
        SingleInstanceGuard.RequestShow();

        Assert.IsTrue(shown.Wait(TimeSpan.FromSeconds(5)));
    }

    [TestMethod]
    public void StartupRegistration_EnableDisable_RoundTripsRegistryValue()
    {
        using var state = new TempUserState();
        var startup = state.Startup;

        startup.Disable();
        Assert.IsFalse(startup.IsEnabled);

        startup.Enable(@"C:\RevitDevTool\DevTools.Daemon.exe");
        Assert.IsTrue(startup.IsEnabled);
        using (var key = Registry.CurrentUser.OpenSubKey(startup.KeyPath))
            Assert.AreEqual($"\"C:\\RevitDevTool\\DevTools.Daemon.exe\" {IpcConstants.DaemonArgs.Background}", key!.GetValue(AppConstants.AutoStartValueName));

        startup.Disable();
        Assert.IsFalse(startup.IsEnabled);
    }

    [TestMethod]
    public void UserSettingsStore_Update_WritesAndReloadsSettings()
    {
        using var state = new TempUserState();
        var store = ServiceDoubles.CreateUserSettingsStore(state.SettingsPath, new UserSettings
        {
            Theme = AppTheme.Light,
            AutoStartEnabled = false,
        });

        store.Update(s =>
        {
            s.Theme = AppTheme.Dark;
            s.AutoStartEnabled = true;
        });

        var loaded = JsonSerializer.Deserialize(
            File.ReadAllText(state.SettingsPath),
            UserSettingsJsonContext.Default.DictionaryStringUserSettings);
        Assert.AreEqual(AppTheme.Dark, loaded![UserSettings.SectionName].Theme);
        Assert.IsTrue(loaded[UserSettings.SectionName].AutoStartEnabled);
        Assert.Contains("\"Theme\"", File.ReadAllText(state.SettingsPath), StringComparison.Ordinal);
    }

    [TestMethod]
    public void AuthOptions_BuildsLoopbackUrls()
    {
        var options = new AuthOptions { LoopbackPort = 17899 };
        Assert.AreEqual("http://127.0.0.1:17899/", options.UriPrefix);
        Assert.AreEqual("http://127.0.0.1:17899/callback", options.RedirectUri);
    }

    [TestMethod]
    public void FileLogging_ConfiguresRollingFileProvider()
    {
        var folderName = $"daemon-log-{Guid.NewGuid():N}";
        var folder = Path.Combine(AppUtils.GetApplicationDataPath(), folderName);

        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Logging:File:Folder"] = folderName,
                    ["Logging:File:RetentionDays"] = "0",
                })
                .Build();

            var services = new ServiceCollection();
            services.AddLogging(logging => FileLogging.Configure(logging, configuration));
            using var provider = services.BuildServiceProvider();
            provider.GetRequiredService<ILoggerFactory>().CreateLogger("test").LogInformation("coverage");

            var logPath = Directory.GetFiles(folder, "log_*.log", SearchOption.AllDirectories);
            Assert.IsNotEmpty(logPath);
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch { /* best-effort */ }
        }
    }
}

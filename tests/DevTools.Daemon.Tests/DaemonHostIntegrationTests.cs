using DevTools.Daemon.Core.Auth;
using DevTools.Daemon.Core.Control;
using DevTools.Daemon.Core.Tunnel;
using DevTools.Daemon.Desktop;
using DevTools.Daemon.Desktop.Updates;
using DevTools.Daemon.Desktop.ViewModels;
using DevTools.Daemon.Desktop.Views;
using DevTools.Daemon.Tests.Support;
using DevTools.Tests.Daemon;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;

namespace DevTools.Daemon.Tests;

[DoNotParallelize]
[TestClass]
public sealed class DaemonHostIntegrationTests
{
    [TestMethod]
    public void CreateDesktop_RegistersDesktopServices()
    {
        HeadlessUi.Run(() =>
        {
            using var host = DesktopHost.Create();
            Assert.IsNotNull(host.Services.GetService<ControlHandler>());
            Assert.IsNotNull(host.Services.GetService<TunnelHostedService>());
            Assert.IsNotNull(host.Services.GetService<ITunnelStatusProvider>());
            Assert.IsNotNull(host.Services.GetRequiredService<TrayMenu>().Updates);
            Assert.IsNull(host.Services.GetRequiredService<DesktopWindows>().Main);
        });
    }

    [TestMethod]
    public void Tray_start_builds_no_shell()
    {
        HeadlessUi.Run(async () =>
        {
            await using var services = ValidatedServices(ServiceDoubles.CreateAuthService().Object);

            var windows = services.GetRequiredService<DesktopWindows>();
            _ = services.GetRequiredService<TrayMenu>();
            _ = services.GetRequiredService<UpdateTray>();

            Assert.IsNull(windows.Shell);
            Assert.ThrowsExactly<InvalidOperationException>(() => services.GetRequiredService<ShellViewModel>());
        });
    }

    [TestMethod]
    public void Closing_window_releases_shell()
    {
        var auth = ServiceDoubles.CreateAuthService();
        HeadlessUi.Run(async () =>
        {
            await using var services = ValidatedServices(auth.Object);
            var windows = services.GetRequiredService<DesktopWindows>();

            windows.ShowMain();
            var first = windows.Shell;
            Assert.IsNotNull(first);
            windows.Main!.Close();

            Assert.IsNull(windows.Shell);
            auth.VerifyRemove(a => a.StateChanged -= It.IsAny<EventHandler<AuthStateArgs>>(), Times.Once);
            windows.ShowMain();
            Assert.AreNotSame(first, windows.Shell);
            windows.Main!.Close();
        });
    }

    [TestMethod]
    public async Task CreateDesktop_StartsControlAndGatewayServices()
    {
        var host = default(IHost);
        HeadlessUi.Run(() =>
        {
            host = DesktopHost.Create();
            _ = host.Services.GetRequiredService<TrayMenu>();
        });
        var lifetime = host!.Services.GetRequiredService<IHostApplicationLifetime>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await host.StartAsync(cts.Token);
        Assert.IsTrue(lifetime.ApplicationStarted.IsCancellationRequested);
        await cts.CancelAsync();
        await host.StopAsync(CancellationToken.None);
        Assert.IsTrue(lifetime.ApplicationStopped.IsCancellationRequested);
        host.Dispose();
    }

    private static ServiceProvider ValidatedServices(IAuthService auth)
    {
        var builder = DesktopHost.CreateBuilder();
        builder.Services.AddSingleton(auth);
        return builder.Services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }
}

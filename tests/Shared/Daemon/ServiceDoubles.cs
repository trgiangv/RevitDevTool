using DevTools.Daemon.Core.Auth;
using DevTools.Daemon.Core.Settings;
using DevTools.Daemon.Core.Tunnel;
using DevTools.FileMetadata.Core;
using DevTools.Hosting;
using DevTools.Ipc;
using DevTools.Mcp.Engine;
using DevTools.Mcp.Engine.Contracts;
using DevTools.Mcp.Engine.Hosts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using Moq;

namespace DevTools.Tests.Daemon;

internal static class ServiceDoubles
{
    public static ServiceProvider CreateEngineServices() => new ServiceCollection()
        .AddLogging()
        .AddFileMetadataReaders()
        .AddMcp()
        .AddHostLaunchCore()
        .BuildServiceProvider();

    public static UserSettingsStore CreateUserSettingsStore(
        string filePath,
        UserSettings? settings = null,
        Action<ConfigurationBuilder>? configure = null)
    {
        settings ??= new UserSettings();
        var builder = new ConfigurationBuilder();
        builder.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["User:Theme"] = settings.Theme.ToString(),
            ["User:AutoStartEnabled"] = settings.AutoStartEnabled.ToString(),
        });
        configure?.Invoke(builder);
        var configuration = builder.Build();

        var monitor = new Mock<IOptionsMonitor<UserSettings>>();
        monitor.Setup(m => m.CurrentValue).Returns(settings);
        return new UserSettingsStore(monitor.Object, configuration, filePath);
    }

    public static Mock<IAuthService> CreateAuthService(
        bool authenticated = false,
        string? accessToken = null)
    {
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.IsAuthenticated).Returns(authenticated);
        auth.Setup(a => a.AccessToken).Returns(accessToken);
        auth.Setup(a => a.UserId).Returns(authenticated ? "user-1" : null);
        auth.Setup(a => a.Email).Returns(authenticated ? "user@example.com" : null);
        auth.Setup(a => a.DisplayName).Returns(authenticated ? "Test User" : null);
        auth.Setup(a => a.AvatarUrl).Returns((string?)null);
        auth.Setup(a => a.SignInAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthResult(true));
        auth.Setup(a => a.SignOutAsync()).Returns(Task.CompletedTask);
        auth.Setup(a => a.RefreshAsync()).ReturnsAsync(authenticated);
        return auth;
    }

    public static Mock<IHostSessions> CreateHostSessions(IReadOnlyList<HostCatalog>? entries = null)
    {
        entries ??= [];
        var catalog = new Catalogs();
        foreach (var entry in entries)
            catalog.Replace(entry);

        var broker = new Mock<IHostSessions>();
        broker.Setup(b => b.Catalog).Returns(catalog);
        broker.Setup(b => b.List()).Returns(() => catalog.List().Select(entry => new HostRow(entry.Info.HostApp ?? "", entry.ProcessId, entry.Info.VersionNumber, true)).ToArray());
        broker.Setup(b => b.RunAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        return broker;
    }

    public static HostCatalog CreateCatalogEntry(
        string hostApp,
        string version,
        int pid,
        string? pipeName = null)
    {
        pipeName ??= HostPipeName.FormatMcp(hostApp, version, pid);
        return new HostCatalog
        {
            ProcessId = pid,
            Info = new HostInfo
            {
                HostApp = hostApp,
                VersionNumber = version,
                ProcessId = pid,
            },
            PipeName = pipeName,
            Tools = Array.Empty<Tool>(),
            Resources = Array.Empty<Resource>(),
            ResourceTemplates = Array.Empty<ResourceTemplate>(),
        };
    }

    public static Mock<IMcpPipeScanner> CreatePipeScanner(IReadOnlyCollection<string>? pipes = null)
    {
        var scanner = new Mock<IMcpPipeScanner>();
        scanner.Setup(s => s.Scan()).Returns(pipes ?? []);
        return scanner;
    }

    public static Mock<ITunnelStatusProvider> CreateTunnelStatus(TunnelStatus status = TunnelStatus.Disconnected)
    {
        var tunnel = new Mock<ITunnelStatusProvider>();
        tunnel.Setup(t => t.Status).Returns(status);
        return tunnel;
    }
}

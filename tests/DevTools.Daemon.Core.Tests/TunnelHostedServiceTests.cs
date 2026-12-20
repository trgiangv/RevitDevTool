using DevTools.Daemon.Core.Auth;
using DevTools.Daemon.Core.Tunnel;
using DevTools.Tests.Daemon;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Threading.Channels;

namespace DevTools.Daemon.Core.Tests;

[TestClass]
public sealed class TunnelHostedServiceTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task TunnelHostedService_ReactsToAuthStateChanges()
    {
        await using var services = ServiceDoubles.CreateEngineServices();
        var auth = ServiceDoubles.CreateAuthService(authenticated: true, accessToken: "token");
        var gateway = new TunnelHostedService(
            auth.Object,
            services.GetRequiredService<DevTools.Mcp.Engine.Hosting.McpEngine>(),
            services.GetRequiredService<DevTools.Mcp.Engine.Hosts.IMcpPipeScanner>(),
            Options.Create(new GatewayOptions { Url = "ws://127.0.0.1:9/tunnel" }),
            NullLoggerFactory.Instance);

        var statuses = Channel.CreateUnbounded<TunnelStatus>();
        gateway.StatusChanged += (_, args) => statuses.Writer.TryWrite(args.Status);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await gateway.StartAsync(cts.Token);
        await WaitForStatusAsync(statuses.Reader, TunnelStatus.Connecting);

        auth.Raise(a => a.StateChanged += null!, new object(), new AuthStateArgs(false));
        await WaitForStatusAsync(statuses.Reader, TunnelStatus.Disconnected);

        auth.Raise(a => a.StateChanged += null!, new object(), new AuthStateArgs(true));
        await WaitForStatusAsync(statuses.Reader, TunnelStatus.Connecting);

        await gateway.StopAsync(CancellationToken.None);
        Assert.AreEqual(TunnelStatus.Disconnected, gateway.Status);
    }

    private async Task WaitForStatusAsync(ChannelReader<TunnelStatus> statuses, TunnelStatus expected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            while (await statuses.ReadAsync(timeout.Token) != expected)
            {
            }
        }
        catch (OperationCanceledException) when (!TestContext.CancellationToken.IsCancellationRequested)
        {
            Assert.Fail($"The tunnel never reported {expected}.");
        }
    }
}

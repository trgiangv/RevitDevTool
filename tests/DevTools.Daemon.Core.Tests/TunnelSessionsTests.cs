using DevTools.Daemon.Core.Tunnel;
using DevTools.Ipc;
using DevTools.Mcp.Engine.Hosts;
using DevTools.Tests.Daemon;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Server;
using System.IO.Pipes;

namespace DevTools.Daemon.Core.Tests;

[TestClass]
public sealed class TunnelSessionsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Sessions_follow_the_tunnel()
    {
        var pipeName = HostPipeName.FormatTest("Revit", Guid.NewGuid().ToString("N")[..8], 4242);
        await using var host = new PipeHost(pipeName);
        var status = TunnelStatus.Disconnected;
        var tunnel = ServiceDoubles.CreateTunnelStatus();
        tunnel.Setup(t => t.Status).Returns(() => status);
        await using var sessions = new HostSessions(ServiceDoubles.CreatePipeScanner([pipeName]).Object, NullLogger<HostSessions>.Instance, NullLoggerFactory.Instance, TimeSpan.FromMilliseconds(100));
        var service = new TunnelSessions(tunnel.Object, sessions);
        await service.StartAsync(TestContext.CancellationToken);

        await Task.Delay(TimeSpan.FromSeconds(3), TestContext.CancellationToken);
        Assert.IsFalse(host.Connected.Task.IsCompleted, "A signed-out Daemon opened a host session.");

        status = TunnelStatus.Connected;
        tunnel.Raise(t => t.StatusChanged += null!, new object(), new TunnelStatusChangedArgs(status));
        await host.Connected.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
        await WaitUntilAsync(() => sessions.GetByProcessId(4242) is not null);
        Assert.IsTrue(sessions.List().Single().Connected);

        status = TunnelStatus.Reconnecting;
        tunnel.Raise(t => t.StatusChanged += null!, new object(), new TunnelStatusChangedArgs(status));
        await WaitUntilAsync(() => sessions.GetByProcessId(4242) is null);
        Assert.IsFalse(sessions.List().Single().Connected);

        await service.StopAsync(TestContext.CancellationToken);
    }

    private async Task WaitUntilAsync(Func<bool> condition)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.IsLessThan(10_000, clock.ElapsedMilliseconds, "Condition not met within 10 s.");
            await Task.Delay(50, TestContext.CancellationToken);
        }
    }

    private sealed class PipeHost : IAsyncDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly NamedPipeServerStream _pipe;
        private readonly Task _serve;

        public PipeHost(string name)
        {
            _pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            _serve = ServeAsync(_stop.Token);
        }

        public TaskCompletionSource Connected { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private async Task ServeAsync(CancellationToken ct)
        {
            try
            {
                await _pipe.WaitForConnectionAsync(ct);
                Connected.TrySetResult();
                await using var server = McpServer.Create(new StreamServerTransport(_pipe, _pipe), new McpServerOptions(), NullLoggerFactory.Instance);
                await server.RunAsync(ct);
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException)
            {
                // ignore
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            await _serve;
            await _pipe.DisposeAsync();
            _stop.Dispose();
        }
    }
}

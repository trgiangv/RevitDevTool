using DevTools.Mcp.Engine.Hosts;
using Moq;

namespace DevTools.Mcp.Engine.Tests;

[TestClass]
public sealed class HostScanServiceTests
{
    [TestMethod]
    public async Task Scan_runs_until_stop()
    {
        var running = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sessions = new Mock<IHostSessions>();
        sessions.Setup(d => d.RunAsync(It.IsAny<CancellationToken>()))
            .Returns<CancellationToken>(ct =>
            {
                running.SetResult(ct);
                return Task.Delay(Timeout.Infinite, ct);
            });

        var service = new HostScanService(sessions.Object);
        await service.StartAsync(CancellationToken.None);
        var token = await running.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await service.StopAsync(CancellationToken.None);

        Assert.IsTrue(token.IsCancellationRequested);
    }
}

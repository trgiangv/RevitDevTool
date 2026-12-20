using DevTools.Daemon.Core.Auth;
using Duende.IdentityModel.OidcClient.Browser;

namespace DevTools.Daemon.Core.Tests;

[TestClass]
public sealed class AuthBrowserTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task InvokeAsync_Cancellation_ReturnsTimeoutOrUnknownError()
    {
        var port = GetFreePort();
        var callback = $"http://127.0.0.1:{port}/callback";
        var browser = new AuthBrowser(new AuthOptions { LoopbackPort = port }, static _ => { });
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        cts.CancelAfter(100);

        var result = await browser.InvokeAsync(
            new BrowserOptions("about:blank", callback),
            cts.Token);

        Assert.IsTrue(
            result.ResultType is BrowserResultType.Timeout or BrowserResultType.UnknownError,
            $"Unexpected result type: {result.ResultType}");
    }

    [TestMethod]
    public async Task ReopenActiveAuthorizationPage_ReusesThePendingListener()
    {
        var port = GetFreePort();
        var callback = $"http://127.0.0.1:{port}/callback";
        var firstOpen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var openCount = 0;
        var browser = new AuthBrowser(
            new AuthOptions { LoopbackPort = port },
            _ =>
            {
                if (Interlocked.Increment(ref openCount) == 1)
                    firstOpen.TrySetResult();
            });

        var invoke = browser.InvokeAsync(
            new BrowserOptions("https://identity.example/authorize", callback),
            TestContext.CancellationToken);

        await firstOpen.Task.WaitAsync(TimeSpan.FromSeconds(3), TestContext.CancellationToken);
        Assert.IsTrue(browser.ReopenActiveAuthPage());
        Assert.AreEqual(2, openCount);

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        using var response = await client.GetAsync($"{callback}?code=abc", TestContext.CancellationToken);
        var result = await invoke.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);

        Assert.AreEqual(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(BrowserResultType.Success, result.ResultType);
        Assert.IsFalse(browser.ReopenActiveAuthPage());
    }

    [TestMethod]
    public async Task InvokeAsync_PortInUse_ReturnsUnknownError()
    {
        var options = new AuthOptions { LoopbackPort = GetFreePort() };
        using var holder = new System.Net.HttpListener();
        holder.Prefixes.Add(options.UriPrefix);
        holder.Start();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(5));

        var browser = new AuthBrowser(options, static _ => { });
        var result = await browser.InvokeAsync(new BrowserOptions("about:blank", options.RedirectUri), cts.Token);

        Assert.AreEqual(BrowserResultType.UnknownError, result.ResultType);
        Assert.IsFalse(string.IsNullOrWhiteSpace(result.Error));
    }

    private static int GetFreePort()
    {
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
    }
}

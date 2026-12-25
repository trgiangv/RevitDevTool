using DevTools.Execution.External;
using DevTools.Execution.External.Handlers;
using DevTools.Hosting;
using DevTools.Ipc;
using Microsoft.Extensions.Logging.Abstractions;
using System.IO.Pipes;
using System.Text.Json;

namespace DevTools.Execution.Tests;

[TestClass]

public sealed class DevToolsPipeServerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Stop_closes_the_pipe()
    {
        using var cts = CreateTimeoutCts(TestContext.CancellationToken);
        var hostInfo = CreateUniqueHostInfo();
        var pipeName = HostPipeName.FormatTest(hostInfo.Host.ToString(), hostInfo.VersionNumber, Environment.ProcessId);
        var server = CreateServer(hostInfo, new InstanceRequestHandler(hostInfo));

        await server.StartAsync(cts.Token);
        while (!File.Exists(@"\\.\pipe\" + pipeName))
            await Task.Delay(20, cts.Token);
        await server.StopAsync(cts.Token);
        server.Dispose();

        using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut);
        Assert.ThrowsExactly<TimeoutException>(() => client.Connect(100));
    }

    [TestMethod]
    public async Task InstanceInfo_roundTrips_over_named_pipe()
    {
        using var cts = CreateTimeoutCts(TestContext.CancellationToken);
        var hostInfo = CreateUniqueHostInfo();
        var pipeName = HostPipeName.FormatTest(hostInfo.Host.ToString(), hostInfo.VersionNumber, Environment.ProcessId);
        using var server = CreateServer(hostInfo, new InstanceRequestHandler(hostInfo));

        await server.StartAsync(cts.Token);
        using var client = await ConnectClientAsync(pipeName, cts.Token);

        var response = await SendRequestAsync(
            client,
            BridgeMessage.Request("1", IpcBridgeMethods.HostInfo),
            cts.Token);

        Assert.IsFalse(response.IsError);
        Assert.IsNotNull(response.Result);
        var info = response.Result!.Value.Deserialize<HostInfo>();
        Assert.IsNotNull(info);
        Assert.AreEqual(hostInfo.Host.ToString(), info!.HostApp);
        Assert.AreEqual(hostInfo.VersionNumber, info.VersionNumber);
        Assert.AreEqual(Environment.ProcessId, info.ProcessId);

        await server.StopAsync(cts.Token);
    }

    [TestMethod]
    public async Task UnknownMethod_returnsMethodNotFound()
    {
        using var cts = CreateTimeoutCts(TestContext.CancellationToken);
        var hostInfo = CreateUniqueHostInfo();
        var pipeName = HostPipeName.FormatTest(hostInfo.Host.ToString(), hostInfo.VersionNumber, Environment.ProcessId);
        using var server = CreateServer(hostInfo, new InstanceRequestHandler(hostInfo));

        await server.StartAsync(cts.Token);
        using var client = await ConnectClientAsync(pipeName, cts.Token);

        var response = await SendRequestAsync(
            client,
            BridgeMessage.Request("9", "tests/unknown"),
            cts.Token);

        Assert.IsTrue(response.IsError);
        Assert.AreEqual(IpcErrorCodes.MethodNotFound, response.ErrorDetail?.Code);
        Assert.Contains("Unknown method", response.ErrorMessage!, StringComparison.OrdinalIgnoreCase);

        await server.StopAsync(cts.Token);
    }

    [TestMethod]
    public async Task Oversize_response_returns_an_error()
    {
        using var cts = CreateTimeoutCts(TestContext.CancellationToken);
        var hostInfo = CreateUniqueHostInfo();
        var pipeName = HostPipeName.FormatTest(hostInfo.Host.ToString(), hostInfo.VersionNumber, Environment.ProcessId);
        using var server = CreateServer(hostInfo, new OversizeHandler());

        await server.StartAsync(cts.Token);
        using var client = await ConnectClientAsync(pipeName, cts.Token);

        var response = await SendRequestAsync(client, BridgeMessage.Request("7", OversizeHandler.Method), cts.Token);

        Assert.IsTrue(response.IsError);
        Assert.AreEqual("7", response.Id);
        Assert.AreEqual("The response is larger than the pipe limit of 16 MB.", response.ErrorMessage);

        await server.StopAsync(cts.Token);
    }

    [TestMethod]
    public async Task Dispose_after_start_always_completes()
    {
        using var cts = CreateTimeoutCts(TestContext.CancellationToken);
        var hostInfo = CreateUniqueHostInfo();
        var server = CreateServer(hostInfo, new InstanceRequestHandler(hostInfo));

        await server.StartAsync(cts.Token);
        server.Dispose();
    }

    private static CancellationTokenSource CreateTimeoutCts(CancellationToken cancellationToken)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(15));
        return cts;
    }

    private static StubHostAppInfo CreateUniqueHostInfo() =>
        new(Guid.NewGuid().ToString("N"));

    private static DevToolsPipeServer CreateServer(IHostAppInfo hostInfo, params IBridgeRequestHandler[] handlers) =>
        new(
            hostInfo,
            handlers,
            NullLogger<DevToolsPipeServer>.Instance);

    private static async Task<BridgePipeConnection> ConnectClientAsync(string pipeName, CancellationToken ct)
    {
        var clientPipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        for (var attempt = 0; attempt < 50; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await clientPipe.ConnectAsync(50, ct).ConfigureAwait(false);
                return new BridgePipeConnection(clientPipe);
            }
            catch (TimeoutException) when (attempt < 49)
            {
                // accept loop may not be listening yet
            }
        }

        clientPipe.Dispose();
        throw new TimeoutException($"Could not connect to pipe '{pipeName}'.");
    }

    private static async Task<BridgeMessage> SendRequestAsync(
        BridgePipeConnection connection,
        BridgeMessage request,
        CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<BridgeMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.MessageReceived += msg => tcs.TrySetResult(msg);
        connection.StartReadLoop();

        await connection.WriteAsync(request, ct).ConfigureAwait(false);
        return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
    }

    private sealed class OversizeHandler : IBridgeRequestHandler
    {
        public const string Method = "tests/oversize";

        public IReadOnlyCollection<string> SupportedMethods { get; } = [Method];

        public Task<BridgeMessage> HandleAsync(
            string requestId,
            string method,
            JsonElement? @params,
            Action<string, JsonElement?> notify,
            CancellationToken ct = default) =>
            Task.FromResult(BridgeMessage.Response(
                requestId,
                JsonSerializer.SerializeToElement(new string('x', BridgePipeConnection.MaxFrameBytes + 1))));
    }

    private sealed class StubHostAppInfo(string version) : IHostAppInfo
    {
        public HostApp Host => HostApp.Revit;
        public string VersionNumber { get; } = version;
        public string? VersionBuild => null;
        public int ProcessId => Environment.ProcessId;
    }
}

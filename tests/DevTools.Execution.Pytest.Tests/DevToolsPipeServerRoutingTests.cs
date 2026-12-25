using DevTools.Execution.External;
using DevTools.Hosting;
using DevTools.Ipc;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text.Json;

namespace DevTools.Execution.Tests;

[TestClass]
public sealed class DevToolsPipeServerRoutingTests
{
    private const string Progress = "tests/progress";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Idle_client_does_not_delay_another()
    {
        var handler = new EmitHandler(count: 200, size: 4096);
        await using var host = await Host.StartAsync(handler, TestContext.CancellationToken);
        using var idle = await host.ConnectPipeAsync();
        using var client = new Client(await host.ConnectPipeAsync());

        var events = await client.RunAsync("1", TestContext.CancellationToken);

        Assert.AreEqual(200, events);
    }

    [TestMethod]
    public async Task Events_of_a_run_arrive_before_its_response()
    {
        var handler = new EmitHandler(count: 500, size: 8192);
        await using var host = await Host.StartAsync(handler, TestContext.CancellationToken);
        using var client = new Client(await host.ConnectPipeAsync());

        var events = await client.RunAsync("1", TestContext.CancellationToken);

        Assert.AreEqual(500, events);
        CollectionAssert.AreEqual(Enumerable.Range(0, 500).ToArray(), client.Order.ToArray());
    }

    [TestMethod]
    public async Task Overflow_closes_only_the_slow_client()
    {
        var flood = new FloodHandler();
        await using var host = await Host.StartAsync(flood, TestContext.CancellationToken);
        using var slow = new BridgePipeConnection(await host.ConnectPipeAsync());
        using var client = new Client(await host.ConnectPipeAsync());

        await slow.WriteAsync(BridgeMessage.Request("slow", FloodHandler.Flood), TestContext.CancellationToken);
        await flood.Cancelled.Task.WaitAsync(Limit, TestContext.CancellationToken);
        var events = await client.RunAsync("1", TestContext.CancellationToken, FloodHandler.Ping);

        Assert.AreEqual(1, events);
        Assert.HasCount(1, host.Log.Warnings);
        Assert.Contains("not reading", host.Log.Warnings.Single(), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Dispose_completes_every_waiting_write()
    {
        var connection = new BridgePipeConnection(new StuckStream());
        var first = connection.WriteAsync(BridgeMessage.Notification(Progress), TestContext.CancellationToken);
        var second = connection.WriteAsync(BridgeMessage.Notification(Progress), TestContext.CancellationToken);

        connection.Dispose();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => first.WaitAsync(Limit));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => second.WaitAsync(Limit));
    }

    private sealed class EmitHandler(int count, int size) : IBridgeRequestHandler
    {
        public const string Method = "tests/emit";

        public IReadOnlyCollection<string> SupportedMethods { get; } = [Method];

        public Task<BridgeMessage> HandleAsync(
            string requestId,
            string method,
            JsonElement? @params,
            Action<string, JsonElement?> notify,
            CancellationToken ct = default)
        {
            var padding = new string('x', size);
            for (var i = 0; i < count; i++)
                notify(Progress, JsonSerializer.SerializeToElement(new { index = i, padding }));

            return Task.FromResult(BridgeMessage.Response(requestId, JsonSerializer.SerializeToElement(true)));
        }
    }

    private sealed class FloodHandler : IBridgeRequestHandler
    {
        public const string Flood = "tests/flood";
        public const string Ping = "tests/ping";

        public TaskCompletionSource<bool> Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyCollection<string> SupportedMethods { get; } = [Flood, Ping];

        public async Task<BridgeMessage> HandleAsync(
            string requestId,
            string method,
            JsonElement? @params,
            Action<string, JsonElement?> notify,
            CancellationToken ct = default)
        {
            if (method == Ping)
            {
                notify(Progress, JsonSerializer.SerializeToElement(new { index = 0 }));
                return BridgeMessage.Response(requestId, JsonSerializer.SerializeToElement(true));
            }

            using var registration = ct.Register(() => Cancelled.TrySetResult(true));
            var data = JsonSerializer.SerializeToElement(new string('x', 1024 * 1024));
            var count = (int)(BridgePipeConnection.MaxPendingBytes / (1024 * 1024)) + 16;
            for (var i = 0; i < count; i++)
                notify(Progress, data);

            await Cancelled.Task.ConfigureAwait(false);
            return BridgeMessage.Response(requestId, JsonSerializer.SerializeToElement(true));
        }
    }

    private sealed class Client : IDisposable
    {
        private readonly BridgePipeConnection _connection;
        private readonly TaskCompletionSource<int> _response = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Client(Stream pipe)
        {
            _connection = new BridgePipeConnection(pipe);
            _connection.MessageReceived += OnMessage;
            _connection.StartReadLoop();
        }

        public ConcurrentQueue<int> Order { get; } = new();

        public async Task<int> RunAsync(string id, CancellationToken ct, string method = EmitHandler.Method)
        {
            await _connection.WriteAsync(BridgeMessage.Request(id, method), ct);
            return await _response.Task.WaitAsync(Limit, ct);
        }

        public void Dispose() => _connection.Dispose();

        private void OnMessage(BridgeMessage message)
        {
            if (message.Type == BridgeMessage.TypeNotification)
                Order.Enqueue(message.Params!.Value.GetProperty("index").GetInt32());
            else
                _response.TrySetResult(Order.Count);
        }
    }

    private sealed class StuckStream : MemoryStream
    {
        private readonly TaskCompletionSource<bool> _never = new();

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            new(_never.Task);
    }

    private sealed class Host : IHostAppInfo, IAsyncDisposable
    {
        private DevToolsPipeServer _server = null!;
        private CancellationToken _ct;

        public WarningLog Log { get; } = new();
        HostApp IHostAppInfo.Host => HostApp.Revit;
        public string VersionNumber { get; } = Guid.NewGuid().ToString("N");
        public string? VersionBuild => null;
        public int ProcessId => Environment.ProcessId;

        public static async Task<Host> StartAsync(IBridgeRequestHandler handler, CancellationToken ct)
        {
            var host = new Host { _ct = ct };
            host._server = new DevToolsPipeServer(host, [handler], host.Log);
            await host._server.StartAsync(ct);
            return host;
        }

        public async Task<NamedPipeClientStream> ConnectPipeAsync()
        {
            var name = HostPipeName.FormatTest(HostApp.Revit.ToString(), VersionNumber, ProcessId);
            var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync((int)Limit.TotalMilliseconds, _ct);
            return pipe;
        }

        public async ValueTask DisposeAsync()
        {
            await _server.StopAsync(CancellationToken.None);
            _server.Dispose();
        }
    }

    private sealed class WarningLog : ILogger<DevToolsPipeServer>
    {
        public ConcurrentQueue<string> Warnings { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning)
                Warnings.Enqueue(formatter(state, exception));
        }
    }
}

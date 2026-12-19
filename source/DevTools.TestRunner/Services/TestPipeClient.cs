using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Transport;
using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text.Json;

namespace DevTools.TestRunner.Services;

public sealed class TestPipeClient : IAsyncDisposable
{

    private readonly BridgePipeConnection _connection;
    private readonly Stream? _pipe;
    private readonly ConcurrentDictionary<string, TaskCompletionSource<BridgeMessage>> _pending = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Guid, Action<TestEvent>> _runEvents = new();
    private volatile bool _disconnected;

    private TestPipeClient(Stream? pipe, BridgePipeConnection connection)
    {
        _pipe = pipe;
        _connection = connection;
        _connection.MessageReceived += OnMessage;
        _connection.Disconnected += OnDisconnected;
    }

    public static async Task<TestPipeClient> ConnectAsync(string pipeName, TimeSpan timeout, CancellationToken ct = default)
    {
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connectCts.CancelAfter(timeout);
        await pipe.ConnectAsync(connectCts.Token).ConfigureAwait(false);

        var connection = new BridgePipeConnection(pipe);
        var client = new TestPipeClient(pipe, connection);
        connection.StartReadLoop();
        return client;
    }

    internal static TestPipeClient ConnectForTesting(Stream stream)
    {
        var connection = new BridgePipeConnection(stream);
        var client = new TestPipeClient(pipe: null, connection);
        connection.StartReadLoop();
        return client;
    }

    public async Task<TestHelloResponse> HelloAsync(TestFrameworkId frameworkId, CancellationToken ct = default)
    {
        var requestId = CreateRequestId("hello");
        var response = await SendCoreAsync(
            requestId,
            BridgeMessage.Request(
                requestId,
                TestingProtocol.Hello,
                JsonSerializer.SerializeToElement(
                    new TestHelloRequest(frameworkId, TestingProtocol.Sender),
                    TestingJsonContext.Default.TestHelloRequest)),
            onEvent: null,
            runId: null,
            ct).ConfigureAwait(false);

        var hello = response.Result!.Value.Deserialize(TestingJsonContext.Default.TestHelloResponse)
            ?? throw new InvalidOperationException("Empty testing hello response.");

        if (TestingProtocol.Mismatch(hello) is { } mismatch)
            throw new HostIncompatibleException(mismatch);

        return hello;
    }

    /// <summary>
    /// Sends <c>testing/run</c>. <paramref name="onEvent"/> runs on the read loop, in pipe
    /// order, so every event is handled before the response completes the call.
    /// </summary>
    public async Task<TestRunResponse> RunAsync(
        TestRunRequest request,
        Action<TestEvent>? onEvent,
        CancellationToken ct = default)
    {
        var requestId = CreateRequestId("run");
        var response = await SendCoreAsync(
            requestId,
            BridgeMessage.Request(
                requestId,
                TestingProtocol.Run,
                JsonSerializer.SerializeToElement(request, TestingJsonContext.Default.TestRunRequest)),
            onEvent,
            request.RunId,
            ct).ConfigureAwait(false);

        return response.Result!.Value.Deserialize(TestingJsonContext.Default.TestRunResponse)
            ?? throw new InvalidOperationException("Empty testing run response.");
    }
    private async Task<BridgeMessage> SendCoreAsync(
        string id,
        BridgeMessage request,
        Action<TestEvent>? onEvent,
        Guid? runId,
        CancellationToken ct)
    {
        var waiter = new TaskCompletionSource<BridgeMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_pending.TryAdd(id, waiter))
            throw new InvalidOperationException($"Duplicate test pipe request id '{id}'.");

        if (runId is { } eventRun && onEvent is not null)
            _runEvents[eventRun] = onEvent;

        try
        {
            ThrowIfDisconnected();
            await _connection.WriteAsync(request, ct).ConfigureAwait(false);
            return await waiter.Task.WaitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _pending.TryRemove(id, out _);
            if (runId is { } activeRun)
                _runEvents.TryRemove(activeRun, out _);
        }
    }

    private void OnMessage(BridgeMessage message)
    {
        if (TryReportNotification(message))
            return;

        if (message.Type != BridgeMessage.TypeResponse || message.Id is null)
            return;

        if (!_pending.TryRemove(message.Id, out var waiter))
            return;

        try
        {
            EnsureSuccess(message);
            waiter.TrySetResult(message);
        }
        catch (Exception ex)
        {
            waiter.TrySetException(ex);
        }
    }

    private bool TryReportNotification(BridgeMessage message)
    {
        if (message.Type != BridgeMessage.TypeNotification || message.Params is null)
            return false;

        if (!string.Equals(message.Method, TestingProtocol.Progress, StringComparison.Ordinal))
            return false;

        var testingEvent = message.Params.Value.Deserialize(TestingJsonContext.Default.TestEvent);
        if (testingEvent is null)
            return true;

        if (_runEvents.TryGetValue(testingEvent.RunId, out var onEvent))
            onEvent(testingEvent);

        return true;
    }

    private void OnDisconnected()
    {
        _disconnected = true;
        foreach (var pending in _pending)
        {
            if (_pending.TryRemove(pending.Key, out var waiter))
                waiter.TrySetException(new IOException("Host pipe disconnected."));
        }
    }

    private void ThrowIfDisconnected()
    {
        if (_disconnected)
            throw new IOException("Host pipe disconnected.");
    }

    private static void EnsureSuccess(BridgeMessage response)
    {
        if (!response.IsError)
            return;

        if (response.ErrorDetail?.Code == TestingProtocol.IncompatibleCode)
            throw new HostIncompatibleException(response.ErrorMessage ?? "Testing protocol incompatible.");

        throw new InvalidOperationException(response.ErrorMessage ?? "Testing request failed.");
    }

    private static string CreateRequestId(string prefix) => $"{prefix}-{Guid.NewGuid():N}";

    public ValueTask DisposeAsync()
    {
        _connection.Disconnected -= OnDisconnected;
        _connection.MessageReceived -= OnMessage;
        OnDisconnected();
        _connection.Dispose();
        _pipe?.Dispose();
        return ValueTask.CompletedTask;
    }
}

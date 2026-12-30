using DevTools.Ipc;
using DevTools.Telemetry;
using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Providers;
using DevTools.Testing.Abstractions.Runtime;
using DevTools.Testing.Host.Loading;
using DevTools.Testing.Transport;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace DevTools.Testing.Host;

/// <summary>
/// Host-side handler for the framework-neutral <c>testing/*</c> protocol.
/// </summary>
public sealed class TestingRequestHandler(
    TestingProviderRegistry registry,
    string host,
    string hostVersion,
    IHostTurns turns,
    ITelemetry? telemetry = null) : IBridgeRequestHandler
{
    private readonly ITelemetry _telemetry = telemetry ?? new NoOpTelemetry();
    private readonly TestingProviderRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    private readonly string _host = host ?? throw new ArgumentNullException(nameof(host));
    private readonly string _hostVersion = hostVersion ?? throw new ArgumentNullException(nameof(hostVersion));
    private readonly IHostTurns _turns = turns ?? throw new ArgumentNullException(nameof(turns));
    private int _isBusy;

    public IReadOnlyCollection<string> SupportedMethods { get; } =
    [
        TestingProtocol.Hello,
        TestingProtocol.Run,
    ];

    public Task<BridgeMessage> HandleAsync(
        string requestId,
        string method,
        JsonElement? @params,
        Action<string, JsonElement?> notify,
        CancellationToken ct = default)
    {
        if (string.Equals(method, TestingProtocol.Hello, StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(HandleHello(requestId, @params));

        if (string.Equals(method, TestingProtocol.Run, StringComparison.OrdinalIgnoreCase))
            return HandleRunAsync(requestId, @params, notify, run => run(), ct);

        return Task.FromResult(BridgeMessage.Error(
            requestId,
            IpcErrorCodes.MethodNotFound,
            $"Unknown method: {method}"));
    }

    private BridgeMessage HandleHello(string requestId, JsonElement? @params)
    {
        if (!TryReadHello(@params, out var request, out var error))
            return Invalid(requestId, error);

        if (TestingProtocol.Mismatch(request) is { } mismatch)
            return TestingProtocol.CreateIncompatibleResponse(requestId, mismatch);

        if (!Enum.IsDefined(request.FrameworkId))
            return Invalid(requestId, "Framework ID is required.");

        TestFrameworkId frameworkId;
        try
        {
            frameworkId = _registry.GetRequired(request.FrameworkId).FrameworkId;
        }
        catch (KeyNotFoundException ex)
        {
            return Invalid(requestId, ex.Message);
        }

        var response = new TestHelloResponse(
            FrameworkId: frameworkId,
            Host: _host,
            HostVersion: _hostVersion,
            ProcessId: Environment.ProcessId,
            IsBusy: Volatile.Read(ref _isBusy) != 0,
            Sender: TestingProtocol.Sender,
            TestingRuntime: TestingProtocol.RuntimeRange);

        return BridgeMessage.Response(
            requestId,
            JsonSerializer.SerializeToElement(response, TestingJsonContext.Default.TestHelloResponse));
    }

    /// <summary>
    /// Reserves the run on the calling (pipe) thread before <paramref name="dispatch"/> queues
    /// it, so a second <c>testing/run</c> is told the host is busy at once. The reservation
    /// ends when the run ends, fails, or is cancelled by a disconnect.
    /// </summary>
    internal Task<BridgeMessage> HandleRunAsync(
        string requestId,
        JsonElement? @params,
        Action<string, JsonElement?> notify,
        Func<Func<Task<BridgeMessage>>, Task<BridgeMessage>> dispatch,
        CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref _isBusy, 1, 0) != 0)
            return Task.FromResult(BridgeMessage.Error(requestId, TestingErrorCodes.Busy, TestingProtocol.BusyMessage));

        return RunReservedAsync();

        async Task<BridgeMessage> RunReservedAsync()
        {
            try
            {
                return await dispatch(() => HandleRun(requestId, @params, notify, cancellationToken)).ConfigureAwait(false);
            }
            finally
            {
                Interlocked.Exchange(ref _isBusy, 0);
            }
        }
    }

    private Task<BridgeMessage> HandleRun(
        string requestId,
        JsonElement? @params,
        Action<string, JsonElement?> notify,
        CancellationToken cancellationToken)
    {
        if (!TryReadRun(@params, out var request, out var error))
            return Task.FromResult(Invalid(requestId, error));

        if (!TryGetProvider(request, requestId, out var provider, out var invalid))
            return Task.FromResult(invalid!);

        return RunProviderAsync(request, provider, requestId, notify, cancellationToken);
    }

    private bool TryGetProvider(
        TestRunRequest request,
        string requestId,
        out ITestFrameworkProvider provider,
        out BridgeMessage? invalid)
    {
        try
        {
            provider = _registry.GetRequired(request.FrameworkId);
            invalid = null;
            return true;
        }
        catch (KeyNotFoundException ex)
        {
            provider = null!;
            invalid = Invalid(requestId, ex.Message);
            return false;
        }
    }

    private async Task<BridgeMessage> RunProviderAsync(
        TestRunRequest request,
        ITestFrameworkProvider provider,
        string requestId,
        Action<string, JsonElement?> notify,
        CancellationToken cancellationToken)
    {
        using var operation = _telemetry.StartOperation(TelemetryKeys.Operation.Test, request.FrameworkId.ToString());
        try
        {
            var sink = new HandlerEventSink(notify);
            sink.Publish(new TestEvent(request.RunId, TestEventKinds.Started, null, null, null));
            var response = await provider.RunAsync(request, sink, _turns, cancellationToken).ConfigureAwait(false);
            if (!response.Cancelled)
                operation.Complete();
            else
                operation.Cancel();

            return BridgeMessage.Response(
                requestId,
                JsonSerializer.SerializeToElement(response, TestingJsonContext.Default.TestRunResponse));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            operation.Cancel();
            return BridgeMessage.Error(
                requestId,
                IpcErrorCodes.InternalError,
                "Request cancelled because the client disconnected.");
        }
        catch (ArgumentException ex)
        {
            operation.Fail();
            return Invalid(requestId, ex.Message);
        }
        catch (TestingRuntimeIncompatibleException ex)
        {
            operation.Fail();
            return TestingProtocol.CreateIncompatibleResponse(requestId, ex.Message);
        }
        catch (Exception ex)
        {
            operation.Fail(ex);
            return BridgeMessage.Error(requestId, TestingErrorCodes.ProviderFailed, ex.ToString());
        }
    }

    private static bool TryReadHello(
        JsonElement? @params,
        [NotNullWhen(true)] out TestHelloRequest? request,
        out string error)
    {
        request = null;
        error = string.Empty;
        if (@params is null)
        {
            error = "Request params are required.";
            return false;
        }

        try
        {
            request = @params.Value.Deserialize(TestingJsonContext.Default.TestHelloRequest);
            if (request is not null) return true;
            error = "Empty hello request.";
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool TryReadRun(
        JsonElement? @params,
        [NotNullWhen(true)] out TestRunRequest? request,
        out string error)
    {
        request = null;
        error = string.Empty;
        if (@params is null)
        {
            error = "Request params are required.";
            return false;
        }

        try
        {
            request = @params.Value.Deserialize(TestingJsonContext.Default.TestRunRequest);
            if (request is not null) return true;
            error = "Empty run request.";
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static BridgeMessage Invalid(string requestId, string error) =>
        BridgeMessage.Error(requestId, TestingErrorCodes.InvalidRequest, error);

    private sealed class HandlerEventSink(Action<string, JsonElement?> notify) : ITestEventSink
    {
        public void Publish(TestEvent testingEvent)
        {
            notify(
                TestingProtocol.Progress,
                JsonSerializer.SerializeToElement(testingEvent, TestingJsonContext.Default.TestEvent));
        }
    }
}

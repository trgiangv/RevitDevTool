using DevTools.Execution.Abstractions;
using DevTools.Hosting;
using DevTools.Ipc;
using DevTools.Telemetry;
using DevTools.Testing.Transport;
using System.Text.Json;

namespace DevTools.Testing.Host;

/// <summary>Runs <c>testing/run</c> on the host context while leaving control messages on the pipe thread.</summary>
public sealed class MarshaledTestRequestHandler : IBridgeRequestHandler, IBridgeNotificationPublisher
{
    private readonly TestingRequestHandler _inner;
    private readonly IHostContextExecutor _hostContext;

    public MarshaledTestRequestHandler(
        TestingProviderRegistry registry,
        IHostAppInfo hostInfo,
        IHostContextExecutor hostContext,
        ITelemetry? telemetry = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(hostInfo);
        _inner = new TestingRequestHandler(registry, hostInfo.Host.ToString(), hostInfo.VersionNumber, telemetry);
        _hostContext = hostContext ?? throw new ArgumentNullException(nameof(hostContext));
    }

    public IReadOnlyCollection<string> SupportedMethods => _inner.SupportedMethods;

    public Action<string, JsonElement?>? NotificationSender
    {
        get => _inner.NotificationSender;
        set => _inner.NotificationSender = value;
    }

    public Task<BridgeMessage> HandleAsync(string requestId, string method, JsonElement? @params,
        CancellationToken ct = default) =>
        string.Equals(method, TestingProtocol.Run, StringComparison.OrdinalIgnoreCase)
            ? _inner.HandleRunAsync(requestId, @params, QueueOnHost, ct)
            : _inner.HandleAsync(requestId, method, @params, ct);

    /// <summary>
    /// The pipe-disconnect token reaches the run inside <paramref name="run"/>, never
    /// <c>ExecuteAsync</c>: cancelling the dispatcher Task while a test is frozen at a
    /// breakpoint leaves idle work running and parks later <c>testing/run</c> forever.
    /// </summary>
    private Task<BridgeMessage> QueueOnHost(Func<BridgeMessage> run)
    {
        ExecutionGuardContext.Mode = ExecutionGuardMode.Suppress;
        // ReSharper disable once MethodSupportsCancellation
        return _hostContext.ExecuteAsync(run);
    }
}

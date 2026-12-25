using DevTools.Telemetry;
using System.Text.Json;
namespace DevTools.Execution.External.Handlers;

/// <summary>
/// CPython pytest over <c>tests/run</c>. PEP 723 prepare runs here via
/// <see cref="PytestDependencyService"/>; IronPython uses
/// <see cref="IpyTestRequestHandler"/> and never installs those packages.
/// </summary>
public sealed class PytestRequestHandler(
    IHostContextExecutor hostContext,
    PytestDependencyService dependencyService,
    PytestExecutionService executionService,
    ITelemetry? telemetry = null) : IBridgeRequestHandler
{
    private readonly ITelemetry _telemetry = telemetry ?? new NoOpTelemetry();

    public IReadOnlyCollection<string> SupportedMethods { get; } =
    [
        PytestBridgeMethods.TestsRun,
    ];

    public Task<BridgeMessage> HandleAsync(
        string requestId,
        string method,
        JsonElement? @params,
        Action<string, JsonElement?> notify,
        CancellationToken ct = default)
    {
        return string.Equals(method, PytestBridgeMethods.TestsRun, StringComparison.OrdinalIgnoreCase)
            ? HandleRunAsync(requestId, @params, notify)
            : Task.FromResult(BridgeMessage.Error(requestId, IpcErrorCodes.MethodNotFound, $"Unknown method: {method}"));

    }

    private async Task<BridgeMessage> HandleRunAsync(
        string id,
        JsonElement? @params,
        Action<string, JsonElement?> notify)
    {
        using var operation = _telemetry.StartOperation(TelemetryKeys.Operation.Test, "pytest");
        if (!PytestExecutionService.TryParseRunRequest(@params, out var request, out var error))
        {
            operation.Fail();
            var invalidRequest = PytestExecutionService.Error("prepare", error ?? "Invalid pytest run request.");
            var invalidRequestJson = JsonSerializer.SerializeToElement(invalidRequest);
            return BridgeMessage.Response(id, invalidRequestJson);
        }

        try
        {
            await dependencyService.PrepareRunAsync(request!).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            operation.Fail();
            var prepareFailure = PytestExecutionService.Error("prepare", "Failed to prepare pytest session.", ex.ToString());
            var prepareJson = JsonSerializer.SerializeToElement(prepareFailure);
            return BridgeMessage.Response(id, prepareJson);
        }

        PytestRunResponse result;
        try
        {
            ExecutionGuardContext.Mode = ExecutionGuardMode.Suppress;
            result = await hostContext
                .ExecuteAsync(() => executionService.Run(request!, CreateProgressCallback(notify)))
                .ConfigureAwait(false);
            operation.Complete();
        }
        catch (Exception ex)
        {
            operation.Fail(ex);
            result = PytestExecutionService.Error("run", "Failed to execute pytest session.", ex.ToString());
        }

        var json = JsonSerializer.SerializeToElement(result);
        return BridgeMessage.Response(id, json);
    }

    private static Action<string> CreateProgressCallback(Action<string, JsonElement?> notify) =>
        resultJson => notify(
            PytestBridgeMethods.NotifyTestProgress,
            JsonSerializer.Deserialize<JsonElement>(resultJson));
}

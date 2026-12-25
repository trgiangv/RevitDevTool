using DevTools.Execution.Abstractions;
using DevTools.Execution.External.Handlers;
using DevTools.Execution.External.Testing;
using DevTools.Ipc;
using System.Text.Json;

namespace DevTools.Execution.Tests;

[TestClass]

public sealed class PytestRequestHandlerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task UnknownMethod_ReturnsMethodNotFound()
    {
        var handler = CreateHandler();

        var response = await handler.HandleAsync("1", "tests/unknown", null, (_, _) => { }, TestContext.CancellationToken);

        Assert.IsTrue(response.IsError);
        Assert.AreEqual(IpcErrorCodes.MethodNotFound, response.ErrorDetail?.Code);
        Assert.Contains("Unknown method", response.ErrorMessage!, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task InvalidParams_ReturnsPreparePhaseErrorResponse()
    {
        var handler = CreateHandler();
        var json = JsonSerializer.SerializeToElement(new { workspace_root = "C:\\ws" });

        var response = await handler.HandleAsync("2", PytestBridgeMethods.TestsRun, json, (_, _) => { }, TestContext.CancellationToken);

        Assert.IsFalse(response.IsError);
        Assert.IsNotNull(response.Result);
        var body = response.Result!.Value.Deserialize<PytestRunResponse>(JsonOptions);
        Assert.IsNotNull(body);
        Assert.AreEqual(1, body!.ExitCode);
        Assert.ContainsSingle(body.CollectionErrors);
        Assert.Contains("[prepare]", body.CollectionErrors[0].Message, StringComparison.Ordinal);
        Assert.Contains("test_root is required", body.CollectionErrors[0].Message, StringComparison.OrdinalIgnoreCase);
    }

    private static PytestRequestHandler CreateHandler() =>
        new(new NoOpHostContextExecutor(), null!, null!);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private sealed class NoOpHostContextExecutor : IHostContextExecutor
    {
        public Task<T> ExecuteAsync<T>(Func<T> handler, CancellationToken token = default) =>
            Task.FromResult(handler());

        public Task ExecuteAsync(Action action, CancellationToken token = default)
        {
            action();
            return Task.CompletedTask;
        }
    }
}

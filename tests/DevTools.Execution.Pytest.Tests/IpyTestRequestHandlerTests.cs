using DevTools.Execution.External.Handlers;
using DevTools.Execution.External.Testing;
using DevTools.Ipc;
using System.Text.Json;

namespace DevTools.Execution.Tests;

[TestClass]

public sealed class IpyTestRequestHandlerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task UnknownMethod_ReturnsMethodNotFound()
    {
        var handler = new IpyTestRequestHandler(null!);

        var response = await handler.HandleAsync("1", "tests/run", null, (_, _) => { }, TestContext.CancellationToken);

        Assert.IsTrue(response.IsError);
        Assert.AreEqual(IpcErrorCodes.MethodNotFound, response.ErrorDetail?.Code);
        Assert.Contains("Unknown method", response.ErrorMessage!, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task InvalidParams_ReturnsPreparePhaseErrorResponse()
    {
        var handler = new IpyTestRequestHandler(null!);
        var json = JsonSerializer.SerializeToElement(new { workspace_root = "C:\\ws" });

        var response = await handler.HandleAsync("2", PytestBridgeMethods.IpyTestsRun, json, (_, _) => { }, TestContext.CancellationToken);

        Assert.IsFalse(response.IsError);
        Assert.IsNotNull(response.Result);
        var body = response.Result!.Value.Deserialize<PytestRunResponse>(JsonOptions);
        Assert.IsNotNull(body);
        Assert.AreEqual(1, body!.ExitCode);
        Assert.ContainsSingle(body.CollectionErrors);
        Assert.Contains("[prepare]", body.CollectionErrors[0].Message, StringComparison.Ordinal);
        Assert.Contains("test_root is required", body.CollectionErrors[0].Message, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public void SupportedMethods_UsesIpyTestsRun_not_tests_run()
    {
        var handler = new IpyTestRequestHandler(null!);

        Assert.Contains(PytestBridgeMethods.IpyTestsRun, handler.SupportedMethods, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(PytestBridgeMethods.TestsRun, handler.SupportedMethods, StringComparer.OrdinalIgnoreCase);
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };
}

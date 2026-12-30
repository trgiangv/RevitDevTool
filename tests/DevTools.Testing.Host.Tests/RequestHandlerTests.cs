using DevTools.Ipc;
using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Host.Loading;
using DevTools.Testing.Transport;
using System.Text.Json;

namespace DevTools.Testing.Host.Tests;

[TestClass]
public sealed class RequestHandlerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Hello_uses_testing_envelope()
    {
        var handler = CreateHandler(out _);
        var response = await Hello(handler, TestingProtocol.Sender);

        Assert.IsFalse(response.IsError);
        var hello = response.Result!.Value.Deserialize(TestingJsonContext.Default.TestHelloResponse)!;
        Assert.AreEqual(TestFrameworkId.NUnit, hello.FrameworkId);
        Assert.AreEqual("Revit", hello.Host);
        Assert.AreEqual(TestingProtocol.Sender, hello.Sender);
        Assert.AreEqual(TestingProtocol.RuntimeRange, hello.TestingRuntime);
    }

    [TestMethod]
    public async Task Newer_compatible_runner_is_accepted()
    {
        var handler = CreateHandler(out _);
        var response = await Hello(handler, Sender("9.0.0", TestingProtocol.CurrentVersion + 1, TestingProtocol.MinVersion));

        Assert.IsFalse(response.IsError);
    }

    [TestMethod]
    public async Task Too_new_runner_says_restart_host()
    {
        var handler = CreateHandler(out _);
        var response = await Hello(handler, Sender("9.0.0", TestingProtocol.CurrentVersion + 1, TestingProtocol.CurrentVersion + 1));

        Assert.IsTrue(response.IsError);
        Assert.AreEqual(TestingProtocol.IncompatibleCode, response.ErrorDetail!.Code);
        Assert.Contains("DevTools.TestRunner 9.0.0 is not compatible with DevTool add-in", response.ErrorMessage!, StringComparison.Ordinal);
        Assert.EndsWith(TestingProtocol.RestartHostMessage, response.ErrorMessage!, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Missing_sender_says_update_RevitDevTool()
    {
        var handler = CreateHandler(out _);
        using var document = JsonDocument.Parse("""{"protocol_version":2,"framework_id":"NUnit"}""");
        var response = await Handle(handler, "1", TestingProtocol.Hello, document.RootElement);

        Assert.IsTrue(response.IsError);
        Assert.AreEqual(TestingProtocol.IncompatibleCode, response.ErrorDetail!.Code);
        Assert.EndsWith(TestingProtocol.UpdateProductMessage, response.ErrorMessage!, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Missing_provider_id_is_rejected()
    {
        var handler = new TestingRequestHandler(
            new TestingProviderRegistry([new FakeProvider(TestFrameworkId.NUnit)]),
            "Revit",
            "2025",
            new QueuedTurns());
        using var document = JsonDocument.Parse("""{"framework_id":""}""");

        var response = await Handle(handler, "1", TestingProtocol.Hello, document.RootElement);

        Assert.IsTrue(response.IsError);
        Assert.AreEqual(TestingErrorCodes.InvalidRequest, response.ErrorDetail!.Code);
    }

    [TestMethod]
    public async Task Discover_methods_are_rejected()
    {
        var handler = CreateHandler(out _);
        var testing = await Handle(handler, "2", "testing/discover", null);

        Assert.IsTrue(testing.IsError);
        Assert.AreEqual(IpcErrorCodes.MethodNotFound, testing.ErrorDetail!.Code);
        Assert.DoesNotContain("testing/discover", handler.SupportedMethods);
    }

    [TestMethod]
    public async Task Bad_argument_allows_next_run()
    {
        var handler = CreateHandler(out var provider);
        provider.RunException = new ArgumentException("bad filter");

        var failed = await Handle(
            handler,
            "1",
            TestingProtocol.Run,
            JsonSerializer.SerializeToElement(
                CreateRunRequest(),
                TestingJsonContext.Default.TestRunRequest));

        Assert.IsTrue(failed.IsError);
        Assert.AreEqual(TestingErrorCodes.InvalidRequest, failed.ErrorDetail!.Code);

        provider.RunException = null;
        var run = await Handle(
            handler,
            "2",
            TestingProtocol.Run,
            JsonSerializer.SerializeToElement(
                CreateRunRequest(),
                TestingJsonContext.Default.TestRunRequest));
        Assert.IsFalse(run.IsError);
    }

    [TestMethod]
    public async Task Runtime_stop_allows_next_run()
    {
        var handler = CreateHandler(out var provider);
        const string sentence = "NUnit is older than what the adapter needs.";
        provider.RunException = new TestingRuntimeIncompatibleException(sentence);

        var failed = await Handle(
            handler,
            "1",
            TestingProtocol.Run,
            JsonSerializer.SerializeToElement(
                CreateRunRequest(),
                TestingJsonContext.Default.TestRunRequest));

        Assert.IsTrue(failed.IsError);
        Assert.AreEqual(TestingErrorCodes.ProtocolIncompatible, failed.ErrorDetail!.Code);
        Assert.AreEqual(sentence, failed.ErrorMessage);

        provider.RunException = null;
        provider.OnRun = request => new TestRunResponse(request.RunId, request.FrameworkId, "gen", [], false, null, null);
        var next = await Handle(
            handler,
            "2",
            TestingProtocol.Run,
            JsonSerializer.SerializeToElement(
                CreateRunRequest(),
                TestingJsonContext.Default.TestRunRequest));

        Assert.IsFalse(next.IsError);
    }

    [TestMethod]
    public async Task Provider_failure_allows_next_run()
    {
        var handler = CreateHandler(out var provider);
        provider.RunException = new InvalidOperationException("provider crashed");

        var failed = await Handle(
            handler,
            "1",
            TestingProtocol.Run,
            JsonSerializer.SerializeToElement(
                CreateRunRequest(),
                TestingJsonContext.Default.TestRunRequest));

        Assert.IsTrue(failed.IsError);
        Assert.AreEqual(TestingErrorCodes.ProviderFailed, failed.ErrorDetail!.Code);

        provider.RunException = null;
        var run = await Handle(
            handler,
            "2",
            TestingProtocol.Run,
            JsonSerializer.SerializeToElement(
                CreateRunRequest(),
                TestingJsonContext.Default.TestRunRequest));
        Assert.IsFalse(run.IsError);
    }

    [TestMethod]
    public async Task Client_disconnect_allows_next_run()
    {
        var handler = CreateHandler(out var provider);
        provider.RunException = new OperationCanceledException();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var cancelled = await handler.HandleAsync(
            "1",
            TestingProtocol.Run,
            JsonSerializer.SerializeToElement(
                CreateRunRequest(),
                TestingJsonContext.Default.TestRunRequest),
            (_, _) => { },
            cts.Token);

        Assert.IsTrue(cancelled.IsError);
        Assert.AreEqual(IpcErrorCodes.InternalError, cancelled.ErrorDetail!.Code);

        provider.RunException = null;
        var run = await Handle(
            handler,
            "2",
            TestingProtocol.Run,
            JsonSerializer.SerializeToElement(
                CreateRunRequest(),
                TestingJsonContext.Default.TestRunRequest));
        Assert.IsFalse(run.IsError);
    }

    [TestMethod]
    public async Task Run_reserved_before_queue_makes_second_run_busy()
    {
        var handler = CreateHandler(out _);
        var queued = new TaskCompletionSource<Func<Task<BridgeMessage>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = handler.HandleRunAsync(
            "1",
            RunParams(),
            (_, _) => { },
            async run =>
            {
                queued.SetResult(run);
                await release.Task;
                return await run();
            },
            CancellationToken.None);

        var second = await Handle(handler, "2", TestingProtocol.Run, RunParams());
        var hello = (await Hello(handler, TestingProtocol.Sender)).Result!.Value
            .Deserialize(TestingJsonContext.Default.TestHelloResponse)!;

        Assert.IsTrue(second.IsError);
        Assert.AreEqual(TestingErrorCodes.Busy, second.ErrorDetail!.Code);
        Assert.AreEqual(TestingProtocol.BusyMessage, second.ErrorMessage);
        Assert.IsTrue(hello.IsBusy);

        await queued.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);
        release.SetResult();
        Assert.IsFalse((await first.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken)).IsError);
        Assert.IsFalse((await Handle(handler, "3", TestingProtocol.Run, RunParams())).IsError);
    }

    [TestMethod]
    public async Task Run_publishes_started_before_any_case()
    {
        var handler = CreateHandler(out _);
        var kinds = new List<string>();
        var run = await handler.HandleAsync(
            "1",
            TestingProtocol.Run,
            RunParams(),
            (_, payload) => kinds.Add(payload!.Value.Deserialize(TestingJsonContext.Default.TestEvent)!.Kind),
            CancellationToken.None);

        Assert.IsFalse(run.IsError);
        Assert.AreEqual(TestEventKinds.Started, kinds.First());
    }
    [TestMethod]
    public void Supported_methods_are_testing_only()
    {
        var handler = new TestingRequestHandler(
            new TestingProviderRegistry([new FakeProvider(TestFrameworkId.NUnit)]),
            "Revit",
            "2025",
            new QueuedTurns());

        Assert.AreSequenceEqual(
            new[] { TestingProtocol.Hello, TestingProtocol.Run },
            handler.SupportedMethods.ToArray());
    }

    static TestingRequestHandler CreateHandler(out FakeProvider provider)
    {
        provider = new FakeProvider(TestFrameworkId.NUnit);
        return new TestingRequestHandler(
            new TestingProviderRegistry([provider]),
            "Revit",
            "2025",
            new QueuedTurns());
    }

    static TestRunRequest CreateRunRequest() =>
        new(
            Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"),
            TestFrameworkId.NUnit,
            new TestAssemblyReference(@"C:\tests\Sample.dll"),
            TestSelection.FromTestIds(["id-1"]));

    static JsonElement RunParams() =>
        JsonSerializer.SerializeToElement(CreateRunRequest(), TestingJsonContext.Default.TestRunRequest);

    static ProtocolSender Sender(string version, int current, int min) => new(version, new ProtocolRange(current, min));

    static Task<BridgeMessage> Hello(TestingRequestHandler handler, ProtocolSender sender) =>
        Handle(handler,
            "1",
            TestingProtocol.Hello,
            JsonSerializer.SerializeToElement(
                new TestHelloRequest(TestFrameworkId.NUnit, sender),
                TestingJsonContext.Default.TestHelloRequest));

    static Task<BridgeMessage> Handle(
        TestingRequestHandler handler,
        string requestId,
        string method,
        JsonElement? @params) =>
        handler.HandleAsync(requestId, method, @params, (_, _) => { }, CancellationToken.None);
}

using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Providers;
using DevTools.Testing.Abstractions.Runtime;

namespace DevTools.Testing.Host.Tests;

[TestClass]
public sealed class ProviderRegistryTests
{
    [TestMethod]
    public void Constructor_rejects_duplicate_ids()
    {
        var ex = Assert.ThrowsExactly<ArgumentException>(() =>
            new TestingProviderRegistry(
            [
                new FakeProvider(TestFrameworkId.NUnit),
                new FakeProvider(TestFrameworkId.NUnit),
            ]));

        Assert.Contains("Duplicate", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void GetRequired_unknown_id_throws()
    {
        var registry = new TestingProviderRegistry([new FakeProvider(TestFrameworkId.NUnit)]);
        Assert.ThrowsExactly<KeyNotFoundException>(() => registry.GetRequired(TestFrameworkId.TUnit));
    }
}

internal sealed class FakeProvider(TestFrameworkId frameworkId) : ITestFrameworkProvider
{
    public TestFrameworkId FrameworkId { get; } = frameworkId;

    public Func<TestRunRequest, TestRunResponse>? OnRun { get; set; }

    public Exception? RunException { get; set; }

    public Task<TestRunResponse> RunAsync(
        TestRunRequest request,
        ITestEventSink eventSink,
        IHostTurns turns,
        CancellationToken cancellationToken)
    {
        if (RunException is not null)
            throw RunException;

        return Task.FromResult(OnRun?.Invoke(request)
            ?? new TestRunResponse(
                request.RunId,
                FrameworkId,
                GenerationId: "gen",
                Results: [],
                Cancelled: false,
                DiagnosticCode: null,
                DiagnosticMessage: null));
    }
}

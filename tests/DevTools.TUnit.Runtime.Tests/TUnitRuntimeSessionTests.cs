using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Runtime;

namespace DevTools.TUnit.Runtime.Tests;

[TestClass]
[DoNotParallelize]
public sealed class TUnitRuntimeSessionTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Names_return_invalid_request_because_the_testhost_mapper_resolves_them()
    {
        var assembly = typeof(TUnitRuntimeSessionTests).Assembly;
        using var session = new TUnitRuntimeSession(assembly, assembly.Location, "gen");
        var response = session.Run(
            CreateRequest(TestSelection.FromNames(["DoesNotExist"])),
            NullSink.Instance,
            TestContext.CancellationToken);

        Assert.AreEqual("testing/invalid_request", response.DiagnosticCode);
        Assert.Contains("Names", response.DiagnosticMessage!, StringComparison.Ordinal);
        Assert.IsEmpty(response.Results);
        Assert.IsFalse(response.Cancelled);
    }

    [TestMethod]
    public void Framework_filter_returns_invalid_request_without_throwing()
    {
        var assembly = typeof(TUnitRuntimeSessionTests).Assembly;
        using var session = new TUnitRuntimeSession(assembly, assembly.Location, "gen");
        var response = session.Run(
            CreateRequest(TestSelection.FromFrameworkFilter("filter-xml", "<filter/>")),
            NullSink.Instance,
            TestContext.CancellationToken);

        Assert.AreEqual("testing/invalid_request", response.DiagnosticCode);
        Assert.Contains("All or TestIds", response.DiagnosticMessage!, StringComparison.Ordinal);
        Assert.IsEmpty(response.Results);
        Assert.IsFalse(response.Cancelled);
    }

    [TestMethod]
    public void Cancelled_run_token_stops_the_run()
    {
        var assembly = typeof(TUnitRuntimeSessionTests).Assembly;
        using var session = new TUnitRuntimeSession(assembly, assembly.Location, "gen");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => session.Run(
            CreateRequest(TestSelection.FromTestIds([])),
            NullSink.Instance,
            cancelled.Token));
    }
    private static TestRunRequest CreateRequest(TestSelection selection) =>
        new(
            Guid.NewGuid(),
            TestFrameworkId.TUnit,
            new TestAssemblyReference(typeof(TUnitRuntimeSessionTests).Assembly.Location),
            selection);

    private sealed class NullSink : ITestEventSink
    {
        public static NullSink Instance { get; } = new();

        public void Publish(TestEvent testingEvent)
        {
        }
    }
}

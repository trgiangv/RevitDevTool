using DevTools.Testing.Abstractions;
using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Transport;
using Microsoft.Testing.Platform.CommandLine;
using Microsoft.Testing.Platform.Configurations;
using Microsoft.Testing.Platform.Extensions.Messages;
using Microsoft.Testing.Platform.Extensions.TestFramework;
using Microsoft.Testing.Platform.Requests;
using System.Diagnostics;

namespace DevTools.TestAdapter;

internal sealed class TestFramework : ITestFramework, IDataProducer
{
    private readonly ITestRunnerTransport? _injectedTransport;
    private readonly ICommandLineOptions? _commandLine;
    private readonly IConfiguration? _configuration;
    private ITestRunnerTransport? _transport;
    private ITestRunnerTransport? _ownedTransport;
    private TestRunSettings? _settings;

    internal TestFramework(
        IServiceProvider serviceProvider,
        ITestRunnerTransport? transport = null)
    {
        _commandLine = serviceProvider.GetService(typeof(ICommandLineOptions)) as ICommandLineOptions;
        _configuration = serviceProvider.GetService(typeof(IConfiguration)) as IConfiguration;
        _injectedTransport = transport;
    }

    public string Uid => "DevTools.TestAdapter";

    public string Version => "1.0.0";

    public string DisplayName => "DevTools.TestAdapter";

    public string Description =>
        "Runs tests inside a Revit or AutoCAD-family host. Requires RevitDevTool.";

    public Type[] DataTypesProduced => [typeof(TestNodeUpdateMessage)];

    public Task<bool> IsEnabledAsync() => Task.FromResult(true);

    public Task<CreateTestSessionResult> CreateTestSessionAsync(CreateTestSessionContext context)
    {
        _ = context;
        return Task.FromResult(new CreateTestSessionResult { IsSuccess = true });
    }

    public async Task ExecuteRequestAsync(ExecuteRequestContext context)
    {
        try
        {
            var assemblyPath = ResolveTestAssemblyPath();

            switch (context.Request)
            {
                case DiscoverTestExecutionRequest discover:
                    await PublishDiscoveredAsync(assemblyPath, discover, context)
                        .ConfigureAwait(false);
                    break;
                case RunTestExecutionRequest run:
                    await PublishRunAsync(assemblyPath, run, context).ConfigureAwait(false);
                    break;
                default:
                    throw new NotSupportedException(
                        $"Unsupported test request '{context.Request.GetType().FullName}'.");
            }
        }
        finally
        {
            context.Complete();
        }
    }

    public Task<CloseTestSessionResult> CloseTestSessionAsync(CloseTestSessionContext context)
    {
        _ownedTransport?.Dispose();
        _transport = null;
        _ownedTransport = null;
        return Task.FromResult(new CloseTestSessionResult { IsSuccess = true });
    }

    internal static List<TestNode> DiscoverNodes(
        string assemblyPath,
        TestSelection selection)
    {
        var cases = SelectCases(assemblyPath, selection);
        return cases.Select(discovered => TestNodeProperties.ToDiscoveredNode(discovered, assemblyPath)).ToList();
    }

    private async Task PublishDiscoveredAsync(
        string assemblyPath,
        DiscoverTestExecutionRequest request,
        ExecuteRequestContext context)
    {
        // Host-free: do not read testconfig host options. A throw here is
        // Test Explorer "discovery aborted: 0 Tests found".
        try
        {
            var filter = ResolveDiscoverSelection(assemblyPath, request.Filter);
            foreach (var node in DiscoverNodes(assemblyPath, filter))
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                await context.MessageBus.PublishAsync(
                        this,
                        new TestNodeUpdateMessage(request.Session.SessionUid, node))
                    .ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (!IsCancellation(ex, context.CancellationToken))
        {
            await context.MessageBus.PublishAsync(
                    this,
                    new TestNodeUpdateMessage(
                        request.Session.SessionUid,
                        TestNodeProperties.CreateErrorNode(
                            "devtools.testadapter.discover",
                            "Test discovery failed",
                            ex)))
                .ConfigureAwait(false);
        }
    }

    private async Task PublishRunAsync(
        string assemblyPath,
        RunTestExecutionRequest request,
        ExecuteRequestContext context)
    {
        try
        {
            var transport = EnsureTransport();
            var options = ApplyDebugParent(_settings!.Host);
            var filter = ResolveExecutionSelection(assemblyPath, request.Filter);
            var bridge = RequireBridge();
            var cases = bridge.Discoverer.Discover(assemblyPath, filter);
            var hostSelection = bridge.RunMapper.ToRunSelection(filter, cases);
            var publish = new RunPublish(
                context,
                request,
                bridge,
                filter,
                cases,
                assemblyPath,
                new Dictionary<string, TestCaseResult>(StringComparer.Ordinal));
            var testCount = Math.Max(cases.Count, IdCount(filter));
            if (await TryPublishEmptyConstrainedAsync(publish, testCount).ConfigureAwait(false))
                return;

            context.CancellationToken.ThrowIfCancellationRequested();

            if (!TryRunHost(
                    transport,
                    publish,
                    options,
                    hostSelection,
                    out var response,
                    out var runError))
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                await PublishHostFailureAsync(publish, runError!).ConfigureAwait(false);
                return;
            }

            await PublishCompletedRunAsync(publish, response).ConfigureAwait(false);
        }
        catch (Exception ex) when (!IsCancellation(ex, context.CancellationToken))
        {
            await PublishRunErrorAsync(context, request, ex).ConfigureAwait(false);
        }
    }

    private static bool IsCancellation(Exception exception, CancellationToken cancellationToken) =>
        exception is OperationCanceledException && cancellationToken.IsCancellationRequested;

    private static int IdCount(TestSelection filter) =>
        filter.Kind == TestSelectionKind.TestIds ? filter.TestIds.Count : 0;

    private readonly record struct RunPublish(
        ExecuteRequestContext Context,
        RunTestExecutionRequest Request,
        TestingDiscoveryBridge Bridge,
        TestSelection Filter,
        IReadOnlyList<TestDiscoveredTest> Cases,
        string AssemblyPath,
        Dictionary<string, TestCaseResult> Streamed);

    private async Task<bool> TryPublishEmptyConstrainedAsync(RunPublish publish, int testCount)
    {
        if (testCount != 0 || !publish.Filter.IsConstrained)
            return false;

        await PublishResultNodesAsync(
                publish,
                publish.Bridge.RunMapper.ResultsForUnreported(publish.Filter, publish.Cases, []))
            .ConfigureAwait(false);
        return true;
    }

    private bool TryRunHost(
        ITestRunnerTransport transport,
        RunPublish publish,
        TestHostOptions runOptions,
        TestSelection hostSelection,
        out TestRunResponse response,
        out Exception? runError)
    {
        try
        {
            var discoveredIds = publish.Cases.Select(test => test.TestId).ToHashSet(StringComparer.Ordinal);
            var request = new TestRunRequest(
                Guid.NewGuid(),
                _settings!.FrameworkId,
                new TestAssemblyReference(Path.GetFullPath(publish.AssemblyPath)),
                hostSelection);
            using (publish.Context.CancellationToken.Register(() => transport.Cancel(request.RunId)))
            {
                response = transport.Run(
                    request,
                    runOptions,
                    testingEvent => PublishStreamedCase(publish, discoveredIds, testingEvent));
            }

            runError = null;
            return true;
        }
        catch (Exception ex)
        {
            response = null!;
            runError = ex;
            return false;
        }
    }

    private void PublishStreamedCase(
        RunPublish publish,
        HashSet<string> discoveredIds,
        TestEvent testingEvent)
    {
        if (testingEvent.Case is not { } streamed)
            return;

        var mapped = publish.Bridge.RunMapper
            .FoldResults(TestSelection.All, publish.Cases, [streamed])
            .FirstOrDefault(result => discoveredIds.Contains(result.TestId));
        if (mapped is null)
            return;
        if (!publish.Streamed.TryAdd(mapped.TestId, mapped))
            return;

        publish.Context.MessageBus.PublishAsync(
                this,
                new TestNodeUpdateMessage(
                    publish.Request.Session.SessionUid,
                    TestNodeProperties.ToResultNode(mapped, publish.AssemblyPath, publish.Cases)))
            .GetAwaiter()
            .GetResult();
    }

    private async Task PublishHostFailureAsync(RunPublish publish, Exception runError)
    {
        var unreported = await PublishUnreportedAsync(publish, publish.Streamed.Values.ToList(), runError.ToString())
            .ConfigureAwait(false);
        if (unreported == 0)
            await PublishRunErrorAsync(publish.Context, publish.Request, runError).ConfigureAwait(false);
    }

    private async Task PublishCompletedRunAsync(RunPublish publish, TestRunResponse response)
    {
        if (response.DiagnosticCode == TestingErrorCodes.ProtocolIncompatible)
        {
            await publish.Context.MessageBus.PublishAsync(
                    this,
                    new TestNodeUpdateMessage(
                        publish.Request.Session.SessionUid,
                        TestNodeProperties.CreateStopNode(response.DiagnosticMessage ?? response.DiagnosticCode)))
                .ConfigureAwait(false);
            return;
        }

        var published = publish.Bridge.RunMapper.FoldResults(publish.Filter, publish.Cases, response.Results);
        await PublishResultNodesAsync(publish, NotYetPublished(published, publish.Streamed))
            .ConfigureAwait(false);
        publish.Context.CancellationToken.ThrowIfCancellationRequested();
        var overlay = DiagnosticOverlay(response);
        var unreportedCount = await PublishUnreportedAsync(publish, published, overlay)
            .ConfigureAwait(false);
        if (unreportedCount == 0 && published.Count == 0 && !string.IsNullOrWhiteSpace(overlay))
        {
            await PublishRunErrorAsync(
                    publish.Context,
                    publish.Request,
                    new InvalidOperationException(overlay))
                .ConfigureAwait(false);
        }
    }

    private static string? DiagnosticOverlay(TestRunResponse response)
    {
        var overlay = response.DiagnosticMessage ?? response.DiagnosticCode;
        if (response.Cancelled)
        {
            overlay ??= "The run was cancelled.";
        }

        return overlay;
    }

    private static IReadOnlyList<TestCaseResult> NotYetPublished(
        IReadOnlyList<TestCaseResult> folded,
        Dictionary<string, TestCaseResult> streamed)
    {
        return folded
            .Where(result => !streamed.TryGetValue(result.TestId, out var early) || early.Outcome != result.Outcome)
            .ToList();
    }

    private async Task PublishResultNodesAsync(RunPublish publish, IReadOnlyList<TestCaseResult> results)
    {
        foreach (var result in results)
        {
            await publish.Context.MessageBus.PublishAsync(
                    this,
                    new TestNodeUpdateMessage(
                        publish.Request.Session.SessionUid,
                        TestNodeProperties.ToResultNode(result, publish.AssemblyPath, publish.Cases)))
                .ConfigureAwait(false);
        }
    }

    private static TestHostOptions ApplyDebugParent(TestHostOptions options) =>
        Debugger.IsAttached
            ? options with { DebugParentPid = Process.GetCurrentProcess().Id }
            : options;

    internal static IReadOnlyList<TestDiscoveredTest> SelectCases(
        string assemblyPath,
        TestSelection selection) =>
        RequireDiscoverer().Discover(assemblyPath, selection);

    private async Task<int> PublishUnreportedAsync(
        RunPublish publish,
        IReadOnlyList<TestCaseResult> hostResults,
        string? overlayMessage)
    {
        var published = 0;
        foreach (var missing in publish.Bridge.RunMapper.ResultsForUnreported(
                     publish.Filter, publish.Cases, hostResults))
        {
            var result = string.IsNullOrWhiteSpace(overlayMessage)
                ? missing
                : missing with { Message = overlayMessage };
            await publish.Context.MessageBus.PublishAsync(
                    this,
                    new TestNodeUpdateMessage(
                        publish.Request.Session.SessionUid,
                        TestNodeProperties.ToResultNode(result, publish.AssemblyPath, publish.Cases)))
                .ConfigureAwait(false);
            published++;
        }

        return published;
    }

    private async Task PublishRunErrorAsync(
        ExecuteRequestContext context,
        RunTestExecutionRequest request,
        Exception exception)
    {
        await context.MessageBus.PublishAsync(
                this,
                new TestNodeUpdateMessage(
                    request.Session.SessionUid,
                    TestNodeProperties.CreateErrorNode(
                        "devtools.testadapter.run",
                        "Test run failed",
                        exception)))
            .ConfigureAwait(false);
    }

    private TestSelection ResolveDiscoverSelection(
        string assemblyPath,
        ITestExecutionFilter? filter)
    {
        var selection = TestExecutionFilters.ToDiscoverFilter(filter, ReadOption(TestCommandLineProvider.FilterOptionName));
        if (selection.Kind != TestSelectionKind.All || !TestExecutionFilters.HasTreeNodeFilter(filter))
            return selection;
        return TestExecutionFilters.ExpandTreeFilter(filter, SelectCases(assemblyPath, TestSelection.All));
    }

    private TestSelection ResolveExecutionSelection(
        string assemblyPath,
        ITestExecutionFilter? filter)
    {
        var selection = TestExecutionFilters.ToRunnerFilter(filter, ReadOption(TestCommandLineProvider.FilterOptionName));
        if (selection.Kind != TestSelectionKind.All || !TestExecutionFilters.HasTreeNodeFilter(filter))
            return selection;
        return TestExecutionFilters.ExpandTreeFilter(filter, SelectCases(assemblyPath, TestSelection.All));
    }

    private string? ReadOption(string name)
    {
        if (_commandLine is null)
            return null;

        return _commandLine.TryGetOptionArgumentList(name, out var arguments)
               && arguments is { Length: > 0 }
            ? arguments[0]
            : null;
    }

    private IConfiguration RequireConfiguration() =>
        _configuration ?? throw new InvalidOperationException(
            "Microsoft.Testing.Platform IConfiguration is required to read the devtools section of testconfig.json.");

    private static TestingDiscoveryBridge RequireBridge() =>
        TestingDiscovery.Current
        ?? throw new InvalidOperationException(
            "Local discovery requires TestingDiscovery.Register from the selected MTP provider hook. "
            + "Set TestingFramework to nunit, tunit, or mstest so RevitDevTool.TestAdapter references the matching sibling.");

    private static ITestDiscoverer RequireDiscoverer() => RequireBridge().Discoverer;

    private ITestRunnerTransport EnsureTransport()
    {
        if (_transport is not null)
            return _transport;

        _settings = TestRunSettingsLoader.Load(
            RequireConfiguration(),
            System.Reflection.Assembly.GetEntryAssembly(),
            ReadOption(TestCommandLineProvider.PidOptionName));
        if (_injectedTransport is not null)
            return _transport = _injectedTransport;

        var runnerPath = TestingRunnerPaths.ResolveRunnerPath(_settings.RunnerPath);
        _ownedTransport = new ProcessTestRunnerClient(runnerPath);
        return _transport = _ownedTransport;
    }

    private static string ResolveTestAssemblyPath()
    {
        var entry = System.Reflection.Assembly.GetEntryAssembly()
            ?? throw new InvalidOperationException("Test entry assembly is not available.");
        return entry.Location;
    }
}

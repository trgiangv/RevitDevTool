using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Runtime;
using DevTools.Testing.Mtp;
using Microsoft.Testing.Platform.Extensions.Messages;
using Microsoft.Testing.Platform.Extensions.TestFramework;
using Microsoft.Testing.Platform.Requests;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using ReflectionAssembly = System.Reflection.Assembly;
using SessionUid = Microsoft.Testing.Platform.TestHost.SessionUid;

namespace DevTools.TUnit.Runtime;

#pragma warning disable TPEXP

internal static class TUnitEngineHost
{
    public static async Task<IReadOnlyList<TestCaseResult>> RunAsync(
        ReflectionAssembly testAssembly,
        TestSelection selection,
        IHostTurns turns,
        Action<IReadOnlyList<TestCaseResult>> publish,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(testAssembly);
        if (selection.Kind == TestSelectionKind.TestIds
            && selection.TestIds.All(string.IsNullOrWhiteSpace))
            return [];

        SourceRegistrar.IsEnabled = true;
        RuntimeHelpers.RunModuleConstructor(testAssembly.ManifestModule.ModuleHandle);
        TUnitSourceCatalog.Retain(testAssembly);
        return await ThreadContext.RunAsync(
            turns,
            async threadContext =>
            {
                using (TUnitHostExecutor.Install(threadContext))
                    return await RunEngine(selection, publish, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<TestCaseResult>> RunEngine(
        TestSelection selection,
        Action<IReadOnlyList<TestCaseResult>> publish,
        CancellationToken cancellationToken)
    {
        var bindings = TUnitEngineBindings.Instance;
        var resultDirectory = Path.Combine(Path.GetTempPath(), "DevTools.tunit");
        Directory.CreateDirectory(resultDirectory);

        var services = bindings.CreateServices(Directory.GetCurrentDirectory(), resultDirectory);
        var framework = bindings.CreateFramework(services);

        var sessionUid = new SessionUid(Guid.NewGuid().ToString("N"));
        var request = new RunTestExecutionRequest(
            bindings.CreateSessionContext(sessionUid),
            CreateFilter(selection));
        using var traceScope = new TestRunTraceScope(CurrentTestId);
        var messageBus = new TUnitEngineMessageBus(traceScope, publish);
        var executeContext = new ExecuteRequestContext(
            request,
            messageBus,
            new TUnitEngineCompletionNotifier(),
            cancellationToken);
        var createContext = bindings.CreateCreateContext(sessionUid, cancellationToken);
        var closeContext = bindings.CreateCloseContext(sessionUid, cancellationToken);

        await framework.CreateTestSessionAsync(createContext).ConfigureAwait(false);
        try
        {
            await framework.ExecuteRequestAsync(executeContext).ConfigureAwait(false);
        }
        finally
        {
            await framework.CloseTestSessionAsync(closeContext).ConfigureAwait(false);
        }

        if (messageBus.BindFailure is { } bindFailure)
            ExceptionDispatchInfo.Capture(bindFailure).Throw();

        return TUnitEngineResults.Map(
            messageBus.Nodes.Values,
            cancellationToken.IsCancellationRequested,
            messageBus.CapturedByUid);
    }

    // Same id the engine publishes as TestNode.Uid. Metadata.DisplayName is not the node's
    // DisplayName (that one is TestContext.GetDisplayName(), with the row arguments).
    private static string? CurrentTestId()
    {
        var id = TestContext.Current?.Metadata.TestDetails.TestId;
        return string.IsNullOrEmpty(id) ? null : id;
    }

    private static ITestExecutionFilter CreateFilter(TestSelection selection)
    {
        if (selection.Kind == TestSelectionKind.All)
            return new NopFilter();

        if (selection.Kind != TestSelectionKind.TestIds)
        {
            throw new ArgumentException(
                "TUnit runtime expects All or TestIds. Map Names/FrameworkFilter before testing/run.",
                nameof(selection));
        }

        var ids = selection.TestIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .Select(id => new TestNodeUid(id))
            .ToArray();
        return new TestNodeUidListFilter(ids);
    }
}

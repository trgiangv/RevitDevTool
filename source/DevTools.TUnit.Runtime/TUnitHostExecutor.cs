using DevTools.Testing.Abstractions.Runtime;
using DevTools.Testing.Mtp;
using TUnit.Core.Interfaces;

namespace DevTools.TUnit.Runtime;

/// <summary>
/// Runs test bodies, hooks and the test class instance lifecycle on the
/// <see cref="ThreadContext"/>. The attribute compiled into the test assembly
/// (<c>TUnitMtpBuilderHook.cs</c> in the adapter package) reads the installed executor
/// from <see cref="TestingProcessHold"/> and gives it to TUnit.
/// </summary>
internal sealed class TUnitHostExecutor(ThreadContext threadContext) : GenericAbstractExecutor, ITestInstanceExecutor
{
    private const string HoldSlot = "tunit.executor";

    public static IDisposable Install(ThreadContext threadContext) => new Installation(new TUnitHostExecutor(threadContext));

    public ValueTask<object> CreateTestInstance(
        TestContext context,
        Func<ValueTask<object>> action,
        CancellationToken cancellationToken) => threadContext.InvokeAsync(action);

    public ValueTask SetTestInstanceProperties(
        TestContext context,
        Func<ValueTask> action,
        CancellationToken cancellationToken) => ExecuteAsync(action);

    public ValueTask InitializeTestInstance(
        TestContext context,
        Func<ValueTask> action,
        CancellationToken cancellationToken) => ExecuteAsync(action);

    public ValueTask DisposeTestInstance(
        TestContext context,
        Func<ValueTask> action,
        CancellationToken cancellationToken) => ExecuteAsync(action);

    protected override async ValueTask ExecuteAsync(Func<ValueTask> action) =>
        await threadContext.InvokeAsync(async () =>
        {
            await action();
            return true;
        }).ConfigureAwait(false);

    private sealed class Installation : IDisposable
    {
        private readonly object?[] _slot = TestingProcessHold.GetOrAdd(HoldSlot, static () => new object?[1]);

        public Installation(TUnitHostExecutor executor) => _slot[0] = executor;

        public void Dispose() => _slot[0] = null;
    }
}

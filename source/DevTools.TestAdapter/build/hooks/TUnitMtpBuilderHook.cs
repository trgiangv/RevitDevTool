using System;
using System.Threading.Tasks;
using DevTools.Testing.Abstractions;
using DevTools.Testing.Abstractions.Runtime;
using Microsoft.Testing.Platform.Builder;
using TUnit.Core;
using TUnit.Core.Interfaces;

[assembly: DevTools.TUnit.MTP.ThreadExecutor]

namespace DevTools.TUnit.MTP;

/// <summary>
/// Microsoft.Testing.Platform builder hook, compiled into the consumer testhost.
/// The generated entry point requires
/// <c>AddExtensions(ITestApplicationBuilder, string[])</c>. The arguments
/// array is unused: this hook only assigns <see cref="TestingDiscovery"/>.
/// Source lives in the adapter package, not DevTools.TUnit.MTP.dll, so the
/// sibling does not reference Microsoft.Testing.Platform.
/// </summary>
public static class TUnitMtpBuilderHook
{
    public static void AddExtensions(ITestApplicationBuilder testApplicationBuilder, string[] arguments)
    {
        if (testApplicationBuilder is null)
            throw new ArgumentNullException(nameof(testApplicationBuilder));
        _ = arguments;
        TestingDiscovery.Register(new TUnitTestDiscoverer());
    }
}

/// <summary>
/// Gives every test and hook of this assembly the executor that DevTools.TUnit.Runtime
/// installs for the run, so they run on the host thread. An executor attribute on a
/// method, a class or this assembly wins.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class ThreadExecutorAttribute
    : Attribute, ITestRegisteredEventReceiver, IHookRegisteredEventReceiver, IScopedAttribute
{
    private static object Executor =>
        TestingProcessHold.GetOrAdd("tunit.executor", () => new object[1])[0];

    public int Order => int.MaxValue;

    public Type ScopeType => typeof(ITestExecutor);

    public ValueTask OnTestRegistered(TestRegisteredContext context)
    {
        if (Executor is ITestExecutor testExecutor)
            context.SetTestExecutor(testExecutor);
        if (Executor is IHookExecutor hookExecutor)
            context.SetHookExecutor(hookExecutor);
        return default;
    }

    public ValueTask OnHookRegistered(HookRegisteredContext context)
    {
        if (context.HookExecutor is null && Executor is IHookExecutor hookExecutor)
            context.HookExecutor = hookExecutor;
        return default;
    }
}

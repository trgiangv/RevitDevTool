using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Runtime;
using Microsoft.Testing.Platform.CommandLine;
using Microsoft.Testing.Platform.Configurations;
using Microsoft.Testing.Platform.Extensions.Messages;
using Microsoft.Testing.Platform.Extensions.OutputDevice;
using Microsoft.Testing.Platform.Logging;
using Microsoft.Testing.Platform.Messages;
using Microsoft.Testing.Platform.OutputDevice;
using Microsoft.Testing.Platform.Requests;
using Microsoft.Testing.Platform.Services;
using System.Diagnostics.CodeAnalysis;

namespace DevTools.TUnit.Runtime;

#pragma warning disable TPEXP

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
internal sealed class TUnitEngineCommandLine : ICommandLineOptions
{
    /// <summary>TUnit.Engine <c>ICommandLineOptions</c> name; keep serial execution on the host thread.</summary>
    public const string MaximumParallelTests = "maximum-parallel-tests";

    public static readonly string[] SerialExecution = ["1"];

    public bool IsOptionSet(string optionName) =>
        string.Equals(optionName, MaximumParallelTests, StringComparison.Ordinal);

    public bool TryGetOptionArgumentList(
        string optionName,
        [NotNullWhen(true)] out string[]? arguments)
    {
        if (string.Equals(optionName, MaximumParallelTests, StringComparison.Ordinal))
        {
            arguments = SerialExecution;
            return true;
        }

        arguments = null;
        return false;
    }
}

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
internal sealed class TUnitEngineConfiguration(string workingDirectory, string resultDirectory) : IConfiguration
{
    public const string ResultDirectory = "platformOptions:resultDirectory";
    public const string CurrentWorkingDirectory = "platformOptions:currentWorkingDirectory";
    public const string TestHostWorkingDirectory = "platformOptions:testHostWorkingDirectory";

    public string? this[string key] => key switch
    {
        ResultDirectory => resultDirectory,
        CurrentWorkingDirectory => workingDirectory,
        TestHostWorkingDirectory => workingDirectory,
        _ => null,
    };
}

internal sealed class TUnitEngineClientInfo : IClientInfo
{
    public string Id => "devtools-revit-host";
    public string Version => "1.0";
    public IClientCapabilities Capabilities { get; } = new TUnitEngineClientCapabilities();
}

internal sealed class TUnitEngineClientCapabilities : IClientCapabilities
{
    public bool IsStateful => false;
}

internal sealed class TUnitEngineLoggerFactory : ILoggerFactory
{
    public ILogger CreateLogger(string categoryName) => TUnitEngineLogger.Instance;
}

internal sealed class TUnitEngineLogger : ILogger
{
    public static readonly TUnitEngineLogger Instance = new();

    public bool IsEnabled(LogLevel logLevel) => false;

    public void Log<TState>(
        LogLevel logLevel,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
    }

    public Task LogAsync<TState>(
        LogLevel logLevel,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        Task.CompletedTask;
}

internal sealed class TUnitEngineOutputDevice : IOutputDevice
{
    public Task DisplayAsync(
        IOutputDeviceDataProducer dataProducer,
        IOutputDeviceData data,
        CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

internal sealed class TUnitEngineMessageBus(
    TestRunTraceScope traceScope,
    Action<IReadOnlyList<TestCaseResult>> publish) : IMessageBus
{
    public Dictionary<string, TestNode> Nodes { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, string?> CapturedByUid { get; } = new(StringComparer.Ordinal);

    public Exception? BindFailure { get; private set; }

    public Task PublishAsync(IDataProducer dataProducer, IData data)
    {
        if (data is not TestNodeUpdateMessage update)
            return Task.CompletedTask;

        var node = update.TestNode;
        BindFailure ??= TUnitEngineBindFailure.TryRead(node);
        var uid = node.Uid.Value;
        Nodes[uid] = node;
        if (!TUnitEngineResults.IsTerminal(node))
            return Task.CompletedTask;

        var captured = traceScope.CompleteCase(uid);
        CapturedByUid.TryGetValue(uid, out var previous);
        CapturedByUid[uid] = TestRunTraceScope.Merge(previous, captured);

        var frameworkOutput = TUnitEngineResults.FrameworkOutput(node);
        if (!string.IsNullOrWhiteSpace(frameworkOutput))
            traceScope.WriteThrough(frameworkOutput);

        publish(TUnitEngineResults.Map([node], runCancelled: false, CapturedByUid));
        return Task.CompletedTask;
    }
}

internal sealed class TUnitEngineCompletionNotifier : IExecuteRequestCompletionNotifier
{
    public void Complete()
    {
    }
}

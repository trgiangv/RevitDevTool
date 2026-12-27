using AcadDevTool.Core;
using Autodesk.AutoCAD.Runtime;
using DevTools.AssemblyIsolation;
using DevTools.AssemblyIsolation.Diagnostics;
using DevTools.Execution.Interfaces;
using DevTools.Execution.Models;
using DevTools.Execution.Providers.Dotnet;
using DevTools.Telemetry;
using Microsoft.Extensions.Logging;
using System.Reflection;
using ZLogger;
namespace AcadDevTool.Adapters;

/// <summary>
/// Runs [CommandMethod] commands by loading the assembly, resolving the type and method from
/// <see cref="CommandItem.FullClassName"/> (<c>TypeFullName.MethodName</c>), and invoking the
/// method (instance or static).
/// </summary>
public sealed class AcadCommandRunner(ILogger<AcadCommandRunner> logger, HostAssemblies hostAssemblies) : ICommandRunner
{
    public ExecutionResult RunCommand(CommandItem commandItem)
    {
#if NET
        var session = AssemblyIsolationSession.Create(
            CommandIsolationPlan.Create(
                commandItem.AssemblyPath,
                hostAssemblies.All(),
                new CommandIsolationDiagnosticSink(logger)));
        return ExecuteInContext(session, commandItem);
#else
        return ExecuteInAppDomain(commandItem);
#endif
    }

    public ExecutionResult RunCompiledCommand(object compiledCommand)
    {
        var type = compiledCommand.GetType();
        var method = FindCommandMethod(type);
        if (method is null)
            return ExecutionResult.Failed($"No [CommandMethod] method found on type '{type.Name}'.");

        var target = method.IsStatic ? null : compiledCommand;
        return InvokeMethod(method, target);
    }

    private static MethodInfo? FindCommandMethod(Type type)
    {
        var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);
        return methods.FirstOrDefault(m =>
            m.GetCustomAttributes(typeof(CommandMethodAttribute), false).Length > 0 &&
            m.GetParameters().Length == 0);
    }

    private ExecutionResult InvokeMethod(MethodInfo method, object? target)
    {
        var before = ReadCommandLine();
        object? returned = null;
        try
        {
            returned = method.Invoke(target, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(TelemetryReporter.MarkExternal(ex.InnerException)).Throw();
        }

        var written = CommandLineHistory.Added(before, ReadCommandLine());
        return ExecutionResult.Succeeded(string.Join("\n", new[] { written, returned as string }.Where(text => !string.IsNullOrEmpty(text))));
    }

    private IReadOnlyList<string> ReadCommandLine()
    {
        try
        {
            return CommandLineHistory.Read();
        }
        catch (System.Exception ex)
        {
            logger.ZLogWarning($"[AcadCommandRunner] Command line text not read: {ex.Message}");
            return [];
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private ExecutionResult ExecuteInContext(AssemblyIsolationSession session, CommandItem commandItem)
    {
        var (typeName, methodName) = SplitFullClassName(commandItem.FullClassName);
        var assembly = session.LoadEntryAssembly();
        var type = assembly.GetType(typeName);
        if (type == null)
            return ExecutionResult.Failed($"Type '{typeName}' not found in assembly.");

        var method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static, null, Type.EmptyTypes, null);
        if (method == null)
            return ExecutionResult.Failed($"Method '{methodName}' not found on type '{typeName}'.");

        var instance = method.IsStatic ? null : Activator.CreateInstance(type);
        return InvokeMethod(method, instance);
    }
#if NETFRAMEWORK
    private ExecutionResult ExecuteInAppDomain(CommandItem commandItem)
    {
        var session = AssemblyIsolationSession.Create(
            CommandIsolationPlan.Create(
                commandItem.AssemblyPath,
                hostAssemblies.All(),
                new CommandIsolationDiagnosticSink(logger)));
        return ExecuteInContext(session, commandItem);
    }
#endif

    private sealed class CommandIsolationDiagnosticSink(ILogger logger) : IAssemblyIsolationDiagnosticSink
    {
        public void Publish(AssemblyIsolationDiagnostic diagnostic)
        {
#if !DEBUG
            if (!diagnostic.IsRejection) return;
#endif
            logger.ZLogDebug($"[AcadCommandRunner] Assembly isolation diagnostic '{diagnostic.Code}': {diagnostic.Message}");
        }
    }

    private static (string TypeName, string MethodName) SplitFullClassName(string fullClassName)
    {
        var lastDot = fullClassName.LastIndexOf('.');
        return lastDot < 0
            ? (fullClassName, "Execute")
            : (fullClassName[..lastDot], fullClassName[(lastDot + 1)..]);
    }
}

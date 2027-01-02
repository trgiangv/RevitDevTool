using DevTools.Execution.Interfaces;
using DevTools.Execution.Models;
using DevTools.Telemetry;
using IronPython.Compiler;
using IronPython.Hosting;
using IronPython.Runtime;
using IronPython.Runtime.Exceptions;
using Microsoft.Scripting;
using Microsoft.Scripting.Hosting;
using System.IO;
using System.Text;

namespace DevTools.Execution.Providers.IronPython;

/// <summary>
/// Embedded IronPython 3.4 host
/// </summary>
internal static class IronPythonExecutor
{
    internal static ExecutionResult Execute(
        string scriptPath,
        string rootPath,
        IIronPythonBridge bridge,
        IronPythonInitializer initializer)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(initializer);
            var engine = initializer.GetOrCreateEngine(bridge);
            IronPythonDebugger.DropUnknownModules(engine, KnownModuleRoots());
            ResetSearchPaths(engine, initializer.BaseSearchPaths, scriptPath, rootPath);
            using var state = new RunState(engine, initializer);

            var isDriver = IsIpyTestDriverScript(scriptPath);
            if (isDriver)
            {
                SetPytestRunning(engine, true);
                UseNativePrint(engine);
            }

            try
            {
                IronPythonDebugger.EnsureCurrentThreadTraced(engine);
                return CompileAndExecute(engine, scriptPath);
            }
            finally
            {
                if (isDriver)
                    SetPytestRunning(engine, false);
            }
        }
        catch (Exception ex)
        {
            return ExecutionResult.Failed(FormatExceptionChain(ex), ex);
        }
    }

    internal static bool IsIpyTestDriverScript(string scriptPath) =>
        string.Equals(Path.GetFileName(scriptPath), "IpyTestDriver.py", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<string> KnownModuleRoots() =>
        PydevdInstaller.IsInstalled() ? [PydevdInstaller.ExtractRoot] : [];

    private static void ResetSearchPaths(
        ScriptEngine engine,
        IReadOnlyList<string> basePaths,
        string scriptPath,
        string rootPath)
    {
        var paths = IronPythonSearchPaths.ForNativeHost(scriptPath, rootPath)
            .Concat(basePaths)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        engine.SetSearchPaths(paths);
        IronPythonDebugger.AddPydevdSearchPath(engine);
    }

    private static void SetPytestRunning(ScriptEngine engine, bool value)
    {
        var sys = engine.GetSysModule();
        if (value)
            sys.SetVariable("__pytest_running__", true);
        else if (sys.ContainsVariable("__pytest_running__"))
            sys.RemoveVariable("__pytest_running__");
    }

    private static void UseNativePrint(ScriptEngine engine)
    {
        dynamic devtool = engine.GetSysModule().GetVariable("__devtool__")!;
        engine.GetBuiltinModule().SetVariable("print", devtool["print"]);
    }

    private sealed class RunState : IDisposable
    {
        private readonly ScriptEngine _engine;
        private readonly ScriptScope _builtins;
        private readonly List<KeyValuePair<string, object?>> _saved;
        private readonly object _exit;
        private readonly object? _streams;

        public RunState(ScriptEngine engine, IronPythonInitializer initializer)
        {
            _engine = engine;
            _builtins = engine.GetBuiltinModule();
            _saved = _builtins.GetItems().Select(item => new KeyValuePair<string, object?>(item.Key, item.Value)).ToList();
            _exit = initializer.ExitRun!;
            _streams = engine.Operations.Invoke(initializer.EnterRun!);
        }

        public void Dispose()
        {
            foreach (var item in _saved)
            {
                if (!_builtins.TryGetVariable(item.Key, out object? current) || !ReferenceEquals(current, item.Value))
                    _builtins.SetVariable(item.Key, item.Value);
            }

            _engine.Operations.Invoke(_exit, _streams);
        }
    }

    private static ExecutionResult CompileAndExecute(ScriptEngine engine, string scriptPath)
    {
        var canonicalPath = Path.GetFullPath(scriptPath);
        var sourceText = File.ReadAllText(canonicalPath, Encoding.UTF8);

        var scope = engine.CreateScope();
        scope.SetVariable("__file__", canonicalPath);
        scope.SetVariable("__name__", "__main__");

        // Same contract as CPython: compile(source, __file__, 'exec') so
        // co_filename is the on-disk path VS Code binds breakpoints to — not
        // a DLR file URI / <string>.
        var script = engine.CreateScriptSourceFromString(
            sourceText,
            canonicalPath,
            SourceCodeKind.File);
        var compilerOptions = (PythonCompilerOptions)engine.GetCompilerOptions(scope);
        compilerOptions.ModuleName = "__main__";
        compilerOptions.Module |= ModuleOptions.Initialize;

        var errors = new CompileErrorListener();
        var command = script.Compile(compilerOptions, errors);
        return command is null
            ? ExecutionResult.Failed(FormatCompileErrors(errors))
            : ExecuteCompiledCommand(engine, command, scope);
    }

    private static ExecutionResult ExecuteCompiledCommand(
        ScriptEngine engine,
        CompiledCode command,
        ScriptScope scope)
    {
        try
        {
            command.Execute(scope);
            return ExecutionResult.Succeeded("IronPython script completed successfully.");
        }
        catch (SystemExitException ex)
        {
            var code = ex.GetExitCode(out var reason);
            if (code == 0)
                return ExecutionResult.Succeeded("IronPython script exited.");

            var detail = reason is null ? "." : $": {reason}";
            return ExecutionResult.Failed($"IronPython script exited with code {code}{detail}");
        }
        catch (Exception exception)
        {
            return ScriptFailure(engine, exception);
        }
    }

    private static ExecutionResult ScriptFailure(ScriptEngine engine, Exception exception)
    {
        var marked = TelemetryReporter.MarkExternal(exception);
        try
        {
            return ExecutionResult.Failed(FormatExecutionException(engine, exception), marked);
        }
        catch (Exception unreadable)
        {
            return ExecutionResult.Failed(FormatUnreadableException(engine, exception, unreadable));
        }
    }

    private static string FormatUnreadableException(ScriptEngine engine, Exception exception, Exception unreadable)
    {
        var lines = engine.GetService<ExceptionOperations>()!.GetStackFrames(exception)
            .Select(frame => $"  File \"{frame.GetFileName()}\", line {frame.GetFileLineNumber()}, in {frame.GetMethodName()}");
        return string.Join(
            Environment.NewLine,
            new[] { "IronPython traceback:" }
                .Concat(lines)
                .Append($"{PythonTypeName(engine, exception)}: its message could not be read ({unreadable.Message})"));
    }

    private static string PythonTypeName(ScriptEngine engine, Exception exception)
    {
        var scope = engine.CreateScope();
        scope.SetVariable("error", exception);
        engine.Execute("try:\n    raise error\nexcept BaseException as caught:\n    name = type(caught).__name__", scope);
        return scope.GetVariable<string>("name")!;
    }

    private static string FormatCompileErrors(CompileErrorListener errors)
    {
        var text = string.Join(Environment.NewLine, errors.Errors);
        return string.IsNullOrEmpty(text)
            ? "IronPython compile failed."
            : $"IronPython compile errors:{Environment.NewLine}{text}";
    }

    private static string FormatExecutionException(ScriptEngine engine, Exception exception)
    {
        var dotnet = string.Join("\n", "Script host traceback:", exception.ToString().Replace("\r\n", "\n"));
        var ipy = engine.GetService<ExceptionOperations>()!.FormatException(exception);
        ipy = string.Join("\n", "IronPython traceback:", ipy.Replace("\r\n", "\n"));
        return ipy + "\n\n" + dotnet;
    }

    private static string FormatExceptionChain(Exception ex)
    {
        var parts = new List<string>();
        for (var e = ex; e != null && parts.Count < 10; e = e.InnerException)
            parts.Add($"{e.GetType().Name}: {e.Message}");

        return string.Join($"{Environment.NewLine} -> ", parts);
    }
}

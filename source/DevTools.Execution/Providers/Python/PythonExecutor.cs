using Python.Runtime;

namespace DevTools.Execution.Providers.Python;

/// <summary>Runs Python one call at a time: module cache, streams and the current folder belong to the whole process.</summary>
public static class PythonExecutor
{
    private static readonly Lock RunLock = new();

    private const string RunSourceScript = """
                                           try:
                                               exec(compile(__source__, __file__, 'exec'), globals())
                                           except SystemExit as __exit__:
                                               if __exit__.code:
                                                   raise
                                           """;

    /// <summary>
    /// Execute a callback within a fresh Python scope.
    /// When <paramref name="rootFolder"/> is provided, resets module cache and configures sys.path
    /// (for file-based scripts). When null, creates a minimal scope (for inline MCP code).
    /// </summary>
    public static T Execute<T>(
        PythonInitializer initializer,
        string anchorFileOrLabel,
        string? rootFolder,
        Func<PyModule, T> action)
    {
        ArgumentNullException.ThrowIfNull(initializer);

        return RunAlone(() =>
        {
            if (!initializer.IsInitialized)
                throw new InvalidOperationException(initializer.NotReadyMessage);

            using var scope = initializer.GlobalScope!.NewScope();
            scope.Set(PythonInstances.File, new PyString(anchorFileOrLabel));

            if (rootFolder is not null)
            {
                scope.Set(PythonInstances.Root, new PyString(rootFolder));
                scope.Exec(PythonEmbedded.ResetScript);
            }

            using var devtool = scope.Eval("__import__('sys').__devtool__");
            using var state = devtool["enter"].Invoke();
            try
            {
                return action(scope);
            }
            finally
            {
                devtool["exit"].Invoke(state);
            }
        });
    }

    public static T RunAlone<T>(Func<T> action)
    {
        lock (RunLock)
        {
            using (Py.GIL())
                return action();
        }
    }

    public static void RunSource(PyModule scope, string source)
    {
        scope.Set(PythonInstances.Source, new PyString(source));
        scope.Exec(RunSourceScript);
    }
}

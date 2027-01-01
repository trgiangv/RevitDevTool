using DevTools.Execution.Models;
using Python.Runtime;
namespace RevitDevTool.Utils;

[PublicAPI]
public static class ExecutionExtensions
{
    private const int MaxDepth = 8;

    public static ExecutionResult ToExecutionResult(this Result result, string message, long durationMs)
    {
        return result switch
        {
            Result.Succeeded => ExecutionResult.Succeeded("Command completed successfully.", durationMs),
            Result.Cancelled => ExecutionResult.Cancelled(
                string.IsNullOrWhiteSpace(message) ? "Command cancelled." : message,
                durationMs),
            _ => ExecutionResult.Failed(
                string.IsNullOrWhiteSpace(message) ? "Command failed." : message,
                durationMs: durationMs)
        };
    }

    public static List<object> AsObjectCollection(this PyObject pyObject)
    {
        using (Py.GIL())
        {
            var found = new List<object>();
            Collect(pyObject, found, depth: 0);
            return found;
        }
    }

    private static void Collect(PyObject source, List<object> found, int depth)
    {
        if (depth == MaxDepth || !IsCollection(source)) return;

        foreach (PyObject item in new PyIterable(source.GetIterator()))
        {
            switch (item.AsManagedObject(typeof(object)))
            {
                case null:
                    break;
                case PyObject nested:
                    Collect(nested, found, depth + 1);
                    break;
                case IEnumerable<object> enumerable:
                    found.AddRange(enumerable);
                    break;
                case var managed:
                    found.Add(managed);
                    break;
            }
        }
    }

    private static bool IsCollection(PyObject source) =>
        source.GetPythonType().Name is "list" or "tuple" or "set" or "frozenset" or "dict_values";
}

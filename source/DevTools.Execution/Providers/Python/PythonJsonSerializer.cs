using Python.Runtime;
using System.Globalization;
using System.Text.Json;
using ZLogger.Scintilla.Public;

namespace DevTools.Execution.Providers.Python;

/// <summary>
/// <see cref="ICustomSerializer"/> that decomposes pythonnet <see cref="PyObject"/>
/// values into JSON using Python's native <c>json.dumps()</c> with a cached
/// serializer function — one cross-boundary call per object instead of
/// many individual PyObject method calls from .NET.
/// <para>
/// <see cref="CanSerialize"/> checks CLR type metadata only (no GIL required).
/// <see cref="WriteJson"/> and <see cref="FormatText"/> acquire the GIL internally
/// via <see cref="Py.GIL()"/>, which is reentrant if the caller already holds it.
/// </para>
/// </summary>
public sealed class PythonJsonSerializer : ICustomSerializer
{
    private PyObject? _serializeFn;
    private const string SerializeFunctionName = "_devtools_serialize";

    private const string SerializeScript = $"""
                                            import json

                                            def {SerializeFunctionName}(value):
                                                try:
                                                    text = json.dumps(value, default=repr, allow_nan=False, ensure_ascii=False)
                                                except Exception:
                                                    text = json.dumps(repr(value), ensure_ascii=False)
                                                return text.encode('utf-8', 'replace').decode('utf-8')
                                            """;

    public bool CanSerialize(Type type)
    {
        return typeof(PyObject).IsAssignableFrom(type);
    }

    public void WriteJson(Utf8JsonWriter writer, object value, int maxDepth, int maxItems)
    {
        if (!PythonEngine.IsInitialized)
        {
            writer.WriteStringValue(value.GetType().FullName);
            return;
        }

        using (Py.GIL())
        {
            var jsonStr = CallSerialize(value);
            using var doc = JsonDocument.Parse(jsonStr);
            doc.RootElement.WriteTo(writer);
        }
    }

    public string? FormatText(object? value)
    {
        if (value is null) return null;

        if (!PythonEngine.IsInitialized)
            return value.GetType().FullName;

        try
        {
            using (Py.GIL())
                return value.ToString();
        }
        catch (Exception ex)
        {
            return $"{value.GetType().FullName}: {ex.Message}";
        }
    }

    private string CallSerialize(object value)
    {
        try
        {
            var fn = GetSerializeFunction();
            using var pyVal = value as PyObject ?? value.ToPython();
            using var result = fn.Invoke(pyVal);
            return result.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new Dictionary<string, string?>
            {
                ["$type"] = value.GetType().FullName,
                ["$error"] = ex.Message
            });
        }
    }

    private PyObject GetSerializeFunction()
    {
        if (_serializeFn is not null)
            return _serializeFn;

        using var scope = Py.CreateScope();
        scope.Exec(SerializeScript);
        _serializeFn = scope.Get(SerializeFunctionName);
        return _serializeFn;
    }
}

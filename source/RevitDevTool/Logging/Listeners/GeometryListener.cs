using Microsoft.Extensions.Logging;
using Python.Runtime;
using RevitDevTool.Controllers;
using RevitDevTool.Utils;
using System.Collections;
using System.Diagnostics;
using ZLogger;

namespace RevitDevTool.Logging.Listeners;

public sealed class GeometryListener(ILogger<GeometryListener> logger) : TraceListener
{
    public override void Write(object? o)
    {
        var geometries = new List<object>();
        Collect(o, geometries, new Stack<object>());
        if (geometries.Count > 0)
            VisualizationController.Add(geometries);
    }

    public override void Write(string? message) { }

    public override void WriteLine(string? message) { }

    private void Collect(object? value, List<object> found, Stack<object> open)
    {
        switch (value)
        {
            case GeometryInstance instance:
                Collect(instance.GetInstanceGeometry(), found, open);
                break;
            case PyObject python:
                Collect(ReadPython(python), found, open);
                break;
            case not null when IsSequence(value):
                CollectItems((IEnumerable)value, found, open);
                break;
            case GeometryObject or Plane or XYZ or BoundingBoxXYZ or Outline:
                found.Add(value);
                break;
        }
    }

    private void CollectItems(IEnumerable items, List<object> found, Stack<object> open)
    {
        if (open.Any(outer => ReferenceEquals(outer, items)))
            return;

        open.Push(items);
        foreach (var item in items)
            Collect(item, found, open);
        open.Pop();
    }
    private static bool IsSequence(object value) => value
        is ICollection<object>
        or IEnumerable<GeometryObject> or IEnumerable<Plane> or IEnumerable<XYZ>
        or IEnumerable<BoundingBoxXYZ> or IEnumerable<Outline>
        or FaceArray or CurveArray or EdgeArray
        or IEnumerable<CurveLoop> or IEnumerable<FaceArray> or IEnumerable<CurveArray> or IEnumerable<EdgeArray>;

    private List<object> ReadPython(PyObject python)
    {
        try
        {
            return python.AsObjectCollection();
        }
        catch (Exception ex)
        {
            logger.ZLogWarning($"Geometry in a Python value could not be read: {ex.Message}");
            return [];
        }
    }
}

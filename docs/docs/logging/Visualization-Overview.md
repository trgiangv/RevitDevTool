# Geometry Visualization

Geometry visualization is currently supported only on Revit through the `DirectContext3D` API. RevitDevTool can display recognized geometry temporarily in the active Revit view; AutoCAD-family hosts support the logging outputs, but not this visualization path.

## How the flow works

Geometry visualization is part of the normal trace pipeline. There is no special visualization command, export format, or model-element workaround:

1. Your add-in or script writes a value through `System.Diagnostics.Trace`.
2. The registered trace listeners receive the value.
3. On Revit, RevitDevTool recognizes supported geometry objects and renders them through `DirectContext3D`.
4. The same trace event can continue to the configured [Log Output](/docs/logging/Observability-Http) targets.

![Geometry drawn in the Revit view while a script runs](/images/features/Feature_Visualization.gif)

The value must reach the listener as an object. Writing only a formatted string produces a normal log entry, not geometry.

## C#, F#, and .NET add-ins

Use the object overload of `Trace.Write` or `Trace.WriteLine`:

```csharp
using Autodesk.Revit.DB;
using System.Diagnostics;

GeometryObject geometry = element.get_Geometry(new Options()).FirstOrDefault();
if (geometry is not null)
    Trace.WriteLine(geometry); // object overload: log + visualize
```

The same flow applies to F# and compiled .NET add-ins. Keep the geometry object intact; do not interpolate it into a string first:

```csharp
Trace.WriteLine(solid);                 // visualizes a Solid
Trace.WriteLine($"Solid: {solid}");     // text log only
```

## Python and IronPython

Both `Trace` and the normal RevitDevTool `print()` flow can visualize geometry. For a single argument, RevitDevTool keeps the raw Python/.NET object when forwarding `print()` to the trace listeners:

```python
from System.Diagnostics import Trace

print(curve)                  # visualizes the curve
print(solid)                  # visualizes the solid
print(point)                  # visualizes the point

# The explicit .NET API is equivalent:
Trace.WriteLine(curve)
```

Use `print()` for ordinary messages as well:

```python
print("Room analysis started")       # normal log output
print("Curve:", curve)              # message + geometry; default separator
```

The object must not be converted to text before it is passed to `print()` or `Trace`. These forms produce text only:

```python
print(f"Curve: {curve}")            # text only
print(str(curve))                   # text only
print(curve, sep=" | ")             # text only
```

For a Python script executed by RevitDevTool, the flow is:

```mermaid
flowchart LR
    P["print(geometry)"] --> T[System.Diagnostics.Trace]
    T --> O["Log outputs<br/>Monitor, File, HTTP"]:::ok
    T --> L{Supported<br/>geometry object?}
    L -->|yes| V["Also shown in the<br/>active Revit view"]:::ok
    L -->|no| X["Log entry only"]:::muted
```

RevitDevTool renders recognized geometry transiently; the model is not modified and no model element is created.

## Supported geometry

- Curves: `Line`, `Arc`, `Ellipse`, `NurbSpline`, `CurveLoop`, and `PolyLine`
- Faces: planar and analytical Revit faces
- `Solid` objects and their edges/faces
- `Mesh` objects
- `XYZ` points
- `BoundingBoxXYZ` and `Outline`
- `Plane`
- The result of `element.get_Geometry(...)`, family instances included

Collections of supported geometry can also be traced. Items of other types are skipped.

### Examples by type

Each of these draws in the active view. `element` is any Revit element you have picked:

```python title="geometry_script.py"
from Autodesk.Revit.DB import Line, Options, Solid, XYZ

print(XYZ(10, 20, 5))                                  # point
print(Line.CreateBound(XYZ(0, 0, 0), XYZ(10, 0, 0)))   # curve

bbox = element.get_BoundingBox(None)
if bbox:
    print(bbox)                                        # bounding box

for geo in element.get_Geometry(Options()):
    if isinstance(geo, Solid) and geo.Volume > 0:
        print(geo)                                     # the solid with its faces and edges
        for face in geo.Faces:
            print(face)                                # each face on its own
```

In C#, pass the same objects to `Trace.Write`, including a whole list of them, as the [`CSharpDemo`](https://github.com/trgiangv/RevitDevTool/tree/main/samples/CSharpDemo) commands do.

## Requirements and behavior

- Geometry is drawn in the active graphical view; a view with no graphics, such as a schedule, shows nothing.
- The Trace Log listener must be enabled.
- The minimum [Log Level](/docs/logging/Logging-Overview) must allow the entry through.
- Geometry is transient and exists only for the current session.
- Use **Clear Geometry** in the Trace panel to remove displayed objects.

## Appearance

Choose how each geometry type is drawn in **Settings → Visualization**: surface color, transparency and scale, edge color and axis color. The side tabs switch between geometry types.

![Visualization settings for surfaces, edges and axes](/images/settings/Settings_Visualization.png)

## Examples

- [C# CurveVisualization.cs](https://github.com/trgiangv/RevitDevTool/blob/main/samples/CSharpDemo/CurveVisualization.cs)
- [C# SolidVisualization.cs](https://github.com/trgiangv/RevitDevTool/blob/main/samples/CSharpDemo/SolidVisualization.cs)
- [Python visualization_curve_script.py](https://github.com/trgiangv/RevitDevTool/blob/main/samples/PythonDemo/commands/visualization_curve_script.py)

## Related

- [Log Level](/docs/logging/Logging-Overview)
- [Log Output](/docs/logging/Observability-Http)

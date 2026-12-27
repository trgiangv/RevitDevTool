# Run code in Revit

## Return text

| Language | Returned to you | Goes to the host log only |
|----------|-----------------|---------------------------|
| C# | `message` | `Trace`, `Debug`, `Console` |
| Python | `print()` | `Trace` |

Return IDs, counts, and short rows, not whole objects. For a large result, write a file and return
its path.

## C#

Send the complete class from the description of `execute_csharp_code`. It is compiled again on each
call, so change it freely.

- Packages: `#r "nuget: NetTopologySuite, 2.6.0"` at the top. Pin the version.
- Other assemblies: `#r "C:\\path\\Library.dll"`, or a framework name such as `#r "PresentationFramework"`.
- The Revit API assemblies are referenced already.
- Set `message` as the last step. When an exception follows it, you get that text and not the error.

## Python

CPython through Python.NET. Read the document inside `run()`, as the tool description shows.

```python
# /// script
# dependencies = ["polars==1.38.1"]
# ///
from Autodesk.Revit import DB
from RevitDevTool.Core import RevitContext

def run():
    import polars as pl
    doc = RevitContext.ActiveDocument
    rooms = DB.FilteredElementCollector(doc).OfCategory(DB.BuiltInCategory.OST_Rooms).ToElements()
    print(pl.DataFrame({"name": [r.Name for r in rooms], "area_ft2": [r.Area for r in rooms]}))

run()
```

- The first use of a package downloads it. An imported package keeps its version until Revit restarts.
- .NET collections need a real type: `List[DB.ElementId](ids)` from `System.Collections.Generic`.

## Differences between years

| Topic | 2022 and 2023 | 2024 and later |
|-------|---------------|----------------|
| Number of an `ElementId` | `IntegerValue` | `Value` (`long`) |

- Units are `ForgeTypeId` in every supported year: `UnitTypeId.Millimeters`, `SpecTypeId.Length`.
  `DisplayUnitType` and `UnitType` no longer exist.
- 2022 to 2024 run .NET Framework 4.8; 2025 and 2026 run .NET 8, or .NET 10 with recent updates; 2027
  runs .NET 10. For 2025 and 2026, use a package that supports .NET 8.
- `element.Id.ToString()` works in every year, and is enough to return an ID.

When a member does not compile, look it up in the API documentation of that year instead of guessing
a second name.

## Preview a change

Make the change, read the outcome, and roll back. The model stays as it was, with no undo step:

```csharp
using (var tx = new Transaction(doc, "Preview"))
{
    tx.Start();
    var deleted = doc.Delete(ids);
    message = deleted.Count + " elements would be deleted";
    tx.RollBack();
}
```

To make several transactions one undo step, put them in a `TransactionGroup` and call `Assimilate()`.

## Dialogs and prompts

- Revit dialogs that open during a call are answered automatically, and warnings are accepted. Do not
  use `TaskDialog.Show` to ask a question: the code gets an automatic answer, not the user's. Ask in
  the chat, before the call.
- `PickObject`, `PickPoint`, and other picks block the call until the user acts. Use them only when the
  user is at Revit and expects it. To use what the user already selected, read
  `uiDocument.Selection.GetElementIds()`.
- A window you create must be modal and must close itself after a timeout, or Revit freezes when
  nobody closes it.

## Show results in the model

- To point the user at elements: `uiDocument.Selection.SetElementIds(ids)` and
  `uiDocument.ShowElements(ids)`.
- To draw points, curves, faces, solids, or boxes without changing the model, pass the object itself to
  `System.Diagnostics.Trace.Write(geometry)`. It appears in the user's Revit view while the RevitDevTool
  log is running. `view_screenshot` does not show it.
- `view_screenshot` captures the active view at 1280 px. Set `uiDocument.ActiveView`, with no open
  transaction, and use a separate call for the capture. For another view or a larger image, use
  `doc.ExportImage` and return the file path.

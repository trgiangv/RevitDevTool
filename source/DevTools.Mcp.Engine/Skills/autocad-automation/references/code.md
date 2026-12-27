# Run code in AutoCAD

## Return text

| Language | Returned to you | Goes to the host log only |
|----------|-----------------|---------------------------|
| C# | `Editor.WriteMessage`, and the value of `public string Execute()` | `Trace`, `Console` |
| Python | `print()` | `Trace` |

With no drawing open there is no `Editor`: return a string. Text that commands print while your code
runs comes back too.

## Context

- Code runs in command context on the main thread, so the active drawing needs no `LockDocument()`.
  Lock a drawing only when it is not the active one.
- Every database read or write needs a transaction. New objects need both `Append…` or `Add` and
  `AddNewlyCreatedDBObject`.
- Setting `DocumentManager.MdiActiveDocument` takes effect after the code returns. Continue in a new call.
- To read a drawing that is not open, use a side database: `new Database(false, true)`, then
  `ReadDwgFile`. Nothing appears on screen.

## Python

```python
from Autodesk.AutoCAD.ApplicationServices.Core import Application
from Autodesk.AutoCAD.DatabaseServices import LayerTableRecord, OpenMode

def run():
    db = Application.DocumentManager.MdiActiveDocument.Database
    tr = db.TransactionManager.StartTransaction()
    try:
        layers = tr.GetObject(db.LayerTableId, OpenMode.ForWrite)
        if not layers.Has("A-NOTE"):
            layer = LayerTableRecord()
            layer.Name = "A-NOTE"
            layers.Add(layer)
            tr.AddNewlyCreatedDBObject(layer, True)
        tr.Commit()
    finally:
        tr.Dispose()
    print("done")

run()
```

- Import each class by name. There is no `DB` alias.
- `tr.Dispose()` in `finally` rolls back when `Commit` did not run.
- Packages go in a `# /// script` header with `dependencies = ["polars==1.38.1"]`. The first use downloads
  them. An imported package keeps its version until the host restarts.
- Plant 3D runs scripts on its own Python, so a package must have a build for that version.

## C#

- Packages: `#r "nuget: NetTopologySuite, 2.6.0"` at the top. Pin the version.
- 2022 to 2024 run .NET Framework 4.8; 2025 and 2026 run .NET 8, or .NET 10 with recent updates; 2027
  runs .NET 10. For 2025 and 2026, use a package that supports .NET 8.
- Assemblies that the host has loaded are referenced already. For another one, add `#r "C:\\path\\Library.dll"`.

## Built-in commands

`doc.Editor.Command("_.ZOOM", "_E")` runs a command and waits for it. Use the `_.` prefix so that it works in every
language, and pass an answer for each prompt, or the command stays open. Prefer the API when it has
the same operation.

## Selection and prompts

- What the user already selected: `doc.Editor.SelectImplied()`.
- Objects by type or layer, with no user: `doc.Editor.SelectAll(new SelectionFilter(...))`.
- `GetEntity`, `GetPoint`, `GetSelection`, and `GetString` block the call until the user answers. Use
  them only when the user is at the host and expects it.
- A window you create must be modal and must close itself after a timeout, or the host freezes when
  nobody closes it.

---
name: autocad-automation
description: Query, change, check, and undo work in a live AutoCAD, Civil 3D, Plant 3D, or other AutoCAD-based product through RevitDevTool. Use when a task needs data from an open drawing or Plant 3D project, edits to it, or AutoCAD .NET API code run against it.
---

# AutoCAD automation

`list_hosts`, `launch_host`, and `read_file_info` are called directly. Every other tool below lives in
the host and is called from a `code_mode` program with `search`, `describe`, `invoke`, and `read`.

## Work in this order

1. **Host.** `list_hosts` gives the `processId` and the product. All products run as `acad.exe`; `hostApp`
   tells them apart. A drawing with Civil 3D or Plant 3D objects needs that product, not plain AutoCAD.
   None running: `launch_host` with `hostApp`, such as `Civil3D` or `Plant3D`.
2. **Drawing.** `open_document` with the full path. Use `readOnly: true` when you only look. Read the
   returned message: it names missing xrefs and, in Civil 3D, broken data references.
3. **Tool.** `search` for the task first. The user may have loaded toolsets with a tool made for it;
   prefer that tool over writing code.
4. **Look before you write.** Read the units, the layers, and a count of the objects by type. The program below does it.
5. **Change.** One call per step the user would want to undo.
6. **Check.** Read back the changed values. For a visual result, zoom and return a `view_screenshot` image.
7. **Undo** a wrong result with `navigate_history`, then check the drawing: the undo is queued, and its counts
   are estimates.

## Tools

| Tool | Use |
|------|-----|
| `execute_csharp_code` | Any AutoCAD, Civil 3D, or Plant 3D API work. Its description has the required class |
| `execute_python_code` | Data work with Python packages, or a short script |
| `view_screenshot` | See the active viewport at 1280 x 720 |
| `navigate_history` | Undo or redo by number of steps |
| `open_document`, `close_document` | Drawings, and Plant 3D projects by their `Project.xml` |
| `run_command`, `add_tools` | Run the user's own add-in commands and tools: the `addin-development` skill |

Read before the first program that runs code: [code.md](references/code.md).
Civil 3D objects and Plant 3D projects: [products.md](references/products.md).

## One program, start to end

```javascript
const pid = 12345;
const code = `
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;

public class Command
{
    [CommandMethod("COUNTOBJECTS")]
    public void Execute()
    {
        var doc = Application.DocumentManager.MdiActiveDocument;
        var db = doc.Database;
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
            var counts = space.Cast<ObjectId>().GroupBy(id => id.ObjectClass.DxfName).Select(g => g.Key + "=" + g.Count());
            doc.Editor.WriteMessage("\\nUnits: " + db.Insunits + "; " + string.Join(", ", counts));
            tr.Commit();
        }
    }
}`;
const result = await invoke("execute_csharp_code", { code }, pid);
return { isError: result.isError, text: result.content.find(block => block.type === "text")?.text };
```

A backslash inside the JavaScript template literal is written twice.

## Errors

| Result | Do |
|--------|----|
| `[COMPILATION ERROR]` | Fix the code. Nothing ran |
| `[RUNTIME ERROR]` | Read the message. A transaction without `Commit` changed nothing; a committed one stays |
| `[DEPENDENCY ERROR]` | Fix the package name or version in the script header |
| `eNotOpenForWrite` | Open the object with `OpenMode.ForWrite`, or call `UpgradeOpen()` |
| `eLockViolation` | The object is in another drawing: use `LockDocument()` on that one |
| `eOnLockedLayer` | The layer is locked. Ask before you unlock it |
| The call does not return | The code waits for a person: a prompt or a window. Ask the user to finish or cancel it |
| The host is gone from `list_hosts` | It closed or crashed: the `addin-development` skill |

## Ask the user first

Saving, purging, detaching xrefs, and closing a drawing with unsaved work. `close_document` **discards
unsaved changes** unless `save` is true.

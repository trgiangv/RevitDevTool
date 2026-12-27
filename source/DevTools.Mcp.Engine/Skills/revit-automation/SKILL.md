---
name: revit-automation
description: Query, change, check, and undo work in a live Revit model through RevitDevTool. Use when a task needs data from an open or cloud Revit model, edits to it, or Revit API code run against it.
---

# Revit automation

`list_hosts`, `launch_host`, and `read_file_info` are called directly. Every other tool below lives in
the host and is called from a `code_mode` program with `search`, `describe`, `invoke`, and `read`.

## Work in this order

1. **Host.** `list_hosts` gives the `processId`. No Revit running: `launch_host`. Pass the
   `processId` to every call when more than one host is connected.
2. **Model.** Read `revit://model/context`: path, units, levels, phases, active view, element
   counts. To open, close, or find a model, see [documents.md](references/documents.md).
3. **Tool.** `search` for the task first. The user may have loaded toolsets with a tool made for it;
   prefer that tool over writing code. `describe` it when the arguments are not obvious.
4. **Look before you write.** Count and list what a change will touch, and check the result with the
   user's request.
5. **Change.** One named transaction per step the user would want to undo.
6. **Check.** Read back the changed values, read `revit://model/warnings`, and return a
   `view_screenshot` image when the result is visual.
7. **Undo** a wrong result with `navigate_history`, then try again. Do not repair it with more edits.

Several of these steps fit in one `code_mode` program. Return only the values you need.

## Tools

| Tool | Use |
|------|-----|
| `execute_csharp_code` | Any Revit API work. Its description has the required class |
| `execute_python_code` | Data work with Python packages, or a short script |
| `find_elements` | Turn an ElementId, UniqueId, or IFC GUID into an element, in the host model or a link |
| `view_screenshot` | See the active view |
| `navigate_history` | Undo or redo by number of steps |
| `open_document`, `close_document`, `find_cloud_model` | [documents.md](references/documents.md) |
| `run_command`, `add_tools` | Run the user's own add-in commands and tools: the `addin-development` skill |

How to return text, use packages, preview a change, and handle dialogs:
[code.md](references/code.md). Read it before the first program that runs code.

## One program, start to end

```javascript
const pid = 12345;
const code = `
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.Attributes;

[Transaction(TransactionMode.Manual)]
public class Command : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var doc = commandData.Application.ActiveUIDocument.Document;
        var unmarked = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Doors)
            .WhereElementIsNotElementType()
            .Where(door => string.IsNullOrEmpty(door.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString()))
            .ToList();
        message = unmarked.Count + " doors have no mark: " + string.Join(", ", unmarked.Take(20).Select(door => door.Id));
        return Result.Succeeded;
    }
}`;
const result = await invoke("execute_csharp_code", { code }, pid);
return { isError: result.isError, text: result.content.find(block => block.type === "text")?.text };
```

## Errors

| Result | Do |
|--------|----|
| `[COMPILATION ERROR]` | Fix the code. Nothing ran |
| `[RUNTIME ERROR]` | Read the message. A transaction that committed before the error stays, so check the model, and undo if needed |
| `[ROLLBACK]` | Revit refused the change and nothing was saved. Change the values, not the code around them |
| `[DEPENDENCY ERROR]` | Fix the package name or version in the script header |
| The name matches more than one process | Pass `processId` |
| The call does not return | The code waits for a person: a pick, or a window. Ask the user to finish or cancel it in Revit |
| The host is gone from `list_hosts` | Revit closed or crashed: the `addin-development` skill |

## Ask the user first

Saving, synchronizing with central, deleting many elements, and closing a model with unsaved work
cannot be undone with `navigate_history`. Do them only when the request says so.

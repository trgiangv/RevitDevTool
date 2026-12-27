---
name: addin-development
description: Build, run, test, and debug the user's own Revit or AutoCAD-family add-ins, scripts, and MCP toolsets inside a live host with RevitDevTool, without restarting it. Also use when a host crashed, hangs, does not connect, or its logs are needed.
---

# Add-in development

RevitDevTool loads a fresh copy of the user's code on every run, so a rebuilt DLL runs in the same
host session.

| Task | Go to |
|------|-------|
| Run a built command or a script file | [Run](#run) |
| Give agents a new tool or resource | [toolsets.md](references/toolsets.md) |
| Write or run automated tests in the host | [tests.md](references/tests.md) |
| Read logs; the host crashed, hangs, or does not connect | [diagnose.md](references/diagnose.md) |

`list_hosts` and `launch_host` are called directly. `run_command` and `add_tools` live in the host:
call them with `invoke` from a `code_mode` program and pass the `processId`.

## Choose the form

| Need | Form |
|------|------|
| One answer, or one change | `execute_csharp_code` or `execute_python_code`, no file |
| A script the user keeps and runs from the panel | A script folder with `run_command` |
| An add-in command with several files | A .NET project with `run_command` |
| A task that agents repeat, with parameters | A toolset with `add_tools` |

## Run

Loop: edit, build for the host's year, run, read the result, repeat.

```javascript
const result = await invoke("run_command", {
    path: "C:/work/MyAddin/bin/Debug/MyAddin.dll",
    entry: "MyAddin.Commands.ExportRooms",
}, processId);
return result.content.find(block => block.type === "text")?.text;
```

| `path` | `entry` |
|--------|---------|
| A Revit `.dll` | Full class name of the `IExternalCommand` |
| An AutoCAD `.dll` | `Namespace.Type.Method` of the `[CommandMethod]` |
| A script folder, not one file | The script, relative to the folder: `*script.py` (CPython), `*_ipy_script.py` (IronPython), `*script.csx`, `*script.fsx` |

- `action: "list"` returns the entry names that `run` accepts. The match is exact.
- `action: "add"` puts a path in the user's Execution panel; `action: "remove"` takes it out. `run`
  adds the path by itself.
- The result has the status, the message, the exception, and the time. Output from `Trace`, `Console`, and
  `print` goes to the host log, not to the result: [diagnose.md](references/diagnose.md).
- A command that shows a window or asks for a pick blocks the call until a person answers. Tell the
  user before you run it.
- Ribbon buttons and `IExternalApplication` startup code do not run this way. They need the add-in installed and
  the host restarted.

## Build for the right year

The project targets one host year and its runtime.

| Host year | Target framework |
|-----------|------------------|
| 2022 to 2024 | `net48` |
| 2025 and 2026 | `net8.0-windows` |
| 2027 | `net10.0-windows` |

Reference the Autodesk API packages for compilation only. A second copy of an assembly that the host
already loaded causes type mismatches.

## Debug

Attach the IDE to the host process (`Revit.exe` or `acad.exe`) for .NET code. For Python, attach to
the port that the RevitDevTool panel shows; the preferred ports are 5678 for CPython and 4567 for
IronPython. Then run the command or script as above.

In Revit, `Trace.Write(geometry)` with a curve, face, solid, point, or box draws it in the user's
view and changes nothing in the model.

---
name: diagnose-host
description: Find out why Revit, AutoCAD, the RevitDevTool Daemon, or DevTools.Mcp crashed, hangs, waits on a dialog, or does not connect, from the process state, RevitDevTool logs, Revit journals, and the Windows Event Log. Use when a host disappears, a call never returns, an add-in does not load, or a log is needed as evidence.
---

# Diagnose a host

Get the evidence first, then the cause. Quote the file and the lines in the report.

## 1. State of the process

```powershell
Get-Process Revit, acad, DevTools.Daemon, DevTools.Mcp -ErrorAction Ignore |
    Select-Object Id, ProcessName, Responding, StartTime, MainWindowTitle
```

| State | Look at |
|-------|---------|
| Runs, not in `list_hosts` | `crash_*` log, then a startup dialog |
| Runs, a call does not return | The dialog in the journal. `Responding` is false during long work too |
| Gone | Event Log and CER, then the end of `log_*` and the journal |
| The Daemon or `DevTools.Mcp` is gone | Event Log, then the Daemon log |

## 2. Collect

```powershell
scripts/collect-logs.ps1 -ProcessId 50416
scripts/collect-logs.ps1 -Since (Get-Date).AddHours(-1)
scripts/collect-logs.ps1 -Since (Get-Date).AddHours(-1) -Destination <scratch folder>
```

It lists the newest first, with the source of each. `-ProcessId` matches the ID in file names and event text;
journals and CER files have no process ID, so use `-Since` for those.

| Source | Place | Tells |
|--------|-------|-------|
| `crash_*` | `%APPDATA%\RevitDevTool\{Year}\Logs\` | The add-in failed at startup, before normal logging |
| `log_*` of a host | The same folder, or the one set in Settings, Logging | Every tool call, answered dialog, and exception |
| `log_*` of the Daemon | `%APPDATA%\RevitDevTool\logs\` | Sessions, gateway, updates |
| Journal | `%LOCALAPPDATA%\Autodesk\Revit\Autodesk Revit {Year}\Journals\` | Last command, dialogs, API errors |
| `event` | Windows Application log | Failed module and exception code; .NET stack of an unhandled exception |
| `cer` | `%LOCALAPPDATA%\Autodesk\CER\` | `cer.log` of the Autodesk crash reporter, one folder for each product |

Assembly-isolation bind lines appear only in Debug host builds: `scripts/build-host.ps1 -HostApp <app> -Year <year> -Mode Debug`.

## 3. Cause

| Evidence | Cause and next step |
|----------|---------------------|
| `crash_*` exists | The stack names the failed step. Common: a missing assembly after a repack |
| `answered` lines in `log_*` end, then nothing | A dialog the guard does not see. The journal names it (`DialogBoxShowing` or `TaskDialog`) |
| The last `tools/call` has no result line | That code crashed the host. Run it again in small steps on a sample model |
| `0xc0000005` in a host module | API use off the main thread, or an object used after its document closed |
| `0xe0434352` | An unhandled .NET exception. The `.NET Runtime` event beside it has the stack |
| `0xc00000fd` | Stack overflow: endless recursion |
| `Exit` in the journal and no event | Someone, or `scripts/build-host.ps1`, closed the host |

Startup dialogs that `launch_host` answers are in `RevitStartupDialogSpec` and `AcadStartupDialogSpec`; dialogs
answered during a call are in [execution-guard.md](../../../docs/architecture/Execution/execution-guard.md).
A new blocking dialog is a product gap: report its ID and text.

Do not end a host that you did not start. It may hold unsaved work.

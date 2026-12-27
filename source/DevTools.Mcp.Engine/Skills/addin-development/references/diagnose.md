# Diagnose a host

Start with `list_hosts`, then see whether the process still runs:

```powershell
Get-Process Revit, acad -ErrorAction Ignore | Select-Object Id, Responding, StartTime, MainWindowTitle
```

| State | Meaning | Do |
|-------|---------|----|
| Listed, a call failed | The code failed | Read the result, then the session log |
| Running, not listed | The add-in did not load, or the host is still starting | Read the newest `crash_*` log. None: look for an open dialog |
| Running, a call does not return | A dialog, a pick, a window, or a long operation | See [Host hangs](#host-hangs) |
| Not running | It was closed, or it crashed | See [Host crashed](#host-crashed) |

## Logs

| Log | Place |
|-----|-------|
| Host session, with `Trace`, `Console`, and `print` output of the user's code | `%APPDATA%\RevitDevTool\{year}\Logs\log_*` |
| Add-in failed at startup | `%APPDATA%\RevitDevTool\{year}\Logs\crash_*` |
| MCP server | `%APPDATA%\RevitDevTool\logs\` |
| Revit journal: every command, dialog, and API error | `%LOCALAPPDATA%\Autodesk\Revit\Autodesk Revit {year}\Journals\journal.*.txt` |

- The session log exists only when file logging is on in Settings, Log. The user can choose another folder there.
- File names contain the process ID. Match it when several hosts ran.
- Read the end of the newest file first:

```powershell
Get-ChildItem "$env:APPDATA\RevitDevTool\2026\Logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 5
Get-Content <file> -Tail 80
```

## Host hangs

The host does one thing at a time, on its main thread. Everything waits while a dialog is open.

1. Ask the user what is on the screen, or read the end of the Revit journal: it names the dialog that opened last.
2. A pick or a window from your code: the user finishes or cancels it.
3. Nothing visible: give a large model time. `Responding` is false during long work too, so it is no
   proof of a hang.
4. Do not end the process without the user's agreement. Unsaved work is lost.

## Host crashed

1. Windows records the module that failed:

```powershell
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Application Error', '.NET Runtime'; StartTime = (Get-Date).AddHours(-2) } |
    Where-Object Message -match 'Revit|acad' | Select-Object -First 5 TimeCreated, ProviderName, Message | Format-List
```

2. The end of the session log shows the last call before the crash. For Revit, the end of the journal shows
   the last command.
3. Run the last code again in small steps on a copy of the model. Stop at the first step that fails.

| Often the cause | Sign |
|-----------------|------|
| API call from another thread, a timer, or a modeless window | `AccessViolationException`, or a crash some time after the command ended |
| Use of an element or a document after it was deleted or closed | `InvalidObjectException`, or an access violation |
| A package that brings another version of an assembly the host uses | `MissingMethodException`, `FileLoadException`, `TypeLoadException` |
| Endless recursion | `.NET Runtime` event with a stack overflow |

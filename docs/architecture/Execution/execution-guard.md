# Execution Guard: Dialog & Failure Suppression

## Purpose

Prevents AI-driven execution (MCP tools, pytest, scripts) from hanging on Revit dialogs or transaction failure UI. When a human cannot interact with the UI, the guard auto-dismisses dialogs and auto-resolves/rollbacks failures.

---

## Architecture

```
Caller sets ExecutionGuardContext.Mode = Suppress
    → RevitHostContextExecutor reads mode from AsyncLocal
        → ExecutionGuard.Begin(Suppress) returns IDisposable
            → DialogSuppressionScope subscribes to UIApplication.DialogBoxShowing
            → FailureSuppressionScope subscribes to Application.FailuresProcessing
        → On scope dispose: unsubscribes if outermost (reference-counted)
    → Only unresolvable rollbacks published to ExecutionGuardContext.RollbackSummary
    → Each answered dialog logged at Information level, also when the handler throws
    → Warning and error counts logged at Debug level
```

---

## Source Map

| File | Role |
|------|------|
| `source/DevTools.Execution.Abstractions/ExecutionGuardMode.cs` | Enum: `Passthrough`, `Suppress` |
| `source/DevTools.Execution.Abstractions/ExecutionGuardContext.cs` | AsyncLocal ambient: mode + rollback summary |
| `source/RevitDevTool.Core/Execution/IExecutionGuard.cs` | Interface (no logging deps) |
| `source/RevitDevTool.Core/Execution/ExecutionGuard.cs` | Factory combining scopes |
| `source/RevitDevTool.Core/Execution/DialogSuppressionScope.cs` | `DialogBoxShowing` handler |
| `source/RevitDevTool.Core/Execution/FailureSuppressionScope.cs` | `FailuresProcessing` handler |
| `source/RevitDevTool.Core/Execution/SuppressedEvents.cs` | What one guard scope suppressed: dialogs, warnings, errors, rollbacks |

---

## Mode Selection

| Caller | Mode | Rationale |
|--------|------|-----------|
| MCP tool/prompt/resource | `Suppress` | AI cannot click dialog buttons |
| Pytest session | `Suppress` | Tests must be deterministic |
| UI command tree / debugger | `Passthrough` (default) | User expects normal dialog behavior |

---

## Dialog Suppression

Subscribes to `UIApplication.DialogBoxShowing` and calls `OverrideResult()`. A dialog that offers
command links needs the id of a link (1001 for the first); `No` is not one of its answers. The
answers never save, overwrite, or create a central model:

| Dialog ID | Answer | Meaning |
|-----------|--------|---------|
| `TaskDialog_Save_File`, `TaskDialog_Save_Family` | No (7) | Do not save |
| `TaskDialog_Really_Print_Or_Export_Temp_View_Modes` | No (7) | Skip export warnings |
| `TaskDialog_Unresolved_References` | 1002 | Ignore missing links and continue opening |
| `TaskDialog_File_Name_In_Use` | 1002 | Append a timestamp, keep the existing local copy |
| `TaskDialog_Loading_Transmitted_File` | 1002 | Work with the model temporarily |
| `TaskDialog_Model_Opened_By_Another_User` | 1001 | Continue and open the file |
| `TaskDialog_Changes_Not_Saved` | 1003 | Do not save the project |
| `TaskDialog_Local_Changes_Not_Synchronized_With_Central` | 1003 | Close the local file, do not synchronize |
| `TaskDialog_Close_Project_Without_Saving`, `TaskDialog_Save_Changes_To_Local_File` | 1001 | Relinquish elements and worksets |
| `TaskDialog_Project_Not_Saved_Recently` | Cancel (2) | Do not save |
| All others | 1 | Dismisses any dialog, whatever its buttons |

The first `OverrideResult` call wins and later ones return false, so a handler that subscribes
inside a guarded call cannot change the answer. `close_document` with `save` therefore saves the
document before it closes it.

The guard is active only while a call runs. `launch_host` opens a Revit model through
`open_document` after the session connects, so the dialogs of that model are answered too.

Each answer is one log line: `[ExecutionGuard] TaskDialog_Unresolved_References answered 1002: <message>`.

**What is NOT affected:**
- `PickObject` / `PickElementsByRectangle` — modal selection, not a `DialogBoxShowing` event
- Modeless dockable panes — not events-based

---

## Failure Suppression

Subscribes to `Application.FailuresProcessing` (adapted from Nice3point RevitToolkit):

| Severity | Action | Result |
|----------|--------|--------|
| Warning | `DeleteWarning()` | Transaction commits normally |
| Error with resolution | `ResolveFailure()` | Transaction commits normally |
| Error without resolution | `ProceedWithRollBack` + `SetClearAfterRollback` | Transaction ROLLED BACK |

---

## Feedback Philosophy

**Only rollbacks are surfaced to AI.** Everything else is noise:

- Warnings dismissed → operation succeeded, AI doesn't need to know
- Errors auto-resolved → Revit fixed it, operation succeeded
- Dialogs answered → expected behavior during automation; the host log has each one
- **Unresolvable failure → ROLLBACK → AI MUST KNOW** (operation failed)

Warnings remain queryable via `Document.GetWarnings()` if the agent needs quality checks after execution.

---

## Reference Counting

Both scopes use a shared static `_refCount`:
- First scope entering → subscribes to event
- Nested scopes → increment count, share subscription
- Last scope disposing → unsubscribes from event

This is safe for the MCP FIFO queue where multiple tool calls may be awaiting execution.

---

## Design Principles

- **RevitDevTool.Core has zero logging dependency** — guard is pure Revit API code
- **Logging lives in host executor** (`RevitHostContextExecutor`) — the host project owns all cross-cutting concerns
- **AsyncLocal propagation** — avoids changing `IHostContextExecutor` interface; each async flow is isolated
- **net48 compatible** — uses `Polyfill` package for `Lock` type; no .NET 9+ APIs

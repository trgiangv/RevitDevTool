# Scenarios

The short form `code_mode: invoke(...)` means one `code_mode` program that makes that call and
returns its result. `pid` is the host process id from `list_hosts`.

- 1: Built-in code execution
- 2: Navigate history
- 3: Vision capture
- 4: Resource-driven development loop
- 5: Error recovery
- 6: Dynamic toolset (RevitMcpToolSet)
- 7: Multi-host
- 8: NuGet and PEP 723 packages
- 9: Resource templates
- 10: Bulk delete warning (dryRun)
- 11: Run a built command (`run_command`)
- 12: Register and reload a toolset (`add_tools`)
- 13: Skills

## 1. Built-in code execution

Goal: `execute_csharp_code` and `execute_python_code` succeed and recover from errors.

```
1. launch_host(hostApp="Revit", filePath="C:\Program Files\Autodesk\Revit 2025\Samples\Snowdon Towers Sample Architectural.rvt")
2. code_mode: search("execute code")
   Expected: execute_csharp_code and execute_python_code with the Revit processId
3. Execute C# — create wall:
   code_mode: invoke("execute_csharp_code", {code: <IExternalCommand creating a wall>}, pid)
   Expected: "Wall created" or similar success
4. Execute C# — intentional error (missing using):
   code_mode: invoke("execute_csharp_code", {code: <code without System.Collections.Generic>}, pid)
   Expected: [COMPILATION ERROR] with CS0246
5. Execute C# — fix and retry
   Expected: Success
6. Execute Python — query elements:
   code_mode: invoke("execute_python_code", {code: <query all walls, print count>}, pid)
   Expected: Element count printed
7. Execute Python — data analysis with PEP 723:
   code_mode: invoke("execute_python_code", {code: <script with # /// script requiring polars>}, pid)
   Expected: Package auto-installs, results printed
```

## 2. Navigate history

Goal: `navigate_history` follows one contract on both hosts.

```
1. Create 3 transactions in Revit (wall, floor, column)
2. code_mode: invoke("navigate_history", {direction:"back", steps:2}, pid)
   Expected: {navigated: 2, operations: [...], back_remaining: 1, forward_available: 2}
3. code_mode: invoke("navigate_history", {direction:"forward", steps:1}, pid)
   Expected: {navigated: 1, forward_available: 1}
4. code_mode: invoke("navigate_history", {direction:"back", steps:99}, pid)
   Expected: Bounded to available stack, undo all
5. code_mode: invoke("navigate_history", {direction:"forward", steps:99}, pid) on empty forward stack
   Expected: "Nothing to redo. Forward stack is empty."
```

Repeat on Civil 3D, passing that host's `processId`:

```
6. Create entities in Civil 3D (line, circle, polyline)
7. code_mode: invoke("navigate_history", {direction:"back", steps:1}, civil_pid)
   Expected: {navigated: 1, operations: ["Group of commands"], ...}
```

Revit undo is synchronous and returns exact stack state. AutoCAD undo queues
commands, so its stack counts are estimates.

## 3. Vision capture

Goal: the `view_screenshot` host tool returns an image an agent can inspect.

```
1. code_mode: const r = await invoke("view_screenshot", null, pid);
   return r.content.find(block => block.type === "image");
   Expected: PNG image block, 1280 px wide
2. Execute code that changes geometry (add wall)
3. Repeat step 1 → expect a different image
4. Compare: AI confirms visual change occurred
```

Return the `ImageContentBlock` itself; a projected object would carry only text.

## 4. Resource-driven development loop

Goal: resources, code, verify, undo in one cycle.

```
1. code_mode: search("model context", {primitiveType: "resource"})
   Expected: revit://model/context, revit://model/warnings
2. code_mode: read("revit://model/context", null, pid) → host version, units, levels, links
3. Plan: create 3-story building structure
4. Execute C# code (level by level) via code_mode: invoke("execute_csharp_code", {code:...}, pid)
5. code_mode: invoke("view_screenshot", null, pid), return the image block → verify
6. If wrong: code_mode: invoke("navigate_history", {direction:"back"}, pid) → retry
7. code_mode: read("revit://model/warnings", null, pid) → check for constraint violations
```

## 5. Error recovery

Goal: measure retries until a recoverable error succeeds (target under 3).

```
1. Execute deliberately wrong code (bad API usage)
   → [RUNTIME ERROR]
2. Read error → fix → retry
   → [COMPILATION ERROR] (missing using)
3. Fix using → retry
   → Success
```

Record retries until success, token cost per retry, and the error categories seen.

## 6. Dynamic toolset (RevitMcpToolSet)

Goal: the toolset's CRUD, query, MEP, and export tools work. Register it with `add_tools` (scenario 12).

```
1. code_mode: invoke("add_tools", {path: "<...>\RevitMcpToolSet.dll"}, pid) → its tools are listed
2. code_mode: search("revit", {limit: 50, processId: pid}), return the names
   → expect 32+ revit_* tools from RevitMcpToolSet
3. code_mode: invoke("revit_find_elements", {filters:{filters:[{type:"category",names:["Walls"]}]}}, pid) → element IDs
4. code_mode: invoke(<status or info tool>, ...) → parameters / health as applicable
5. code_mode: invoke(<create or place tool>, ...) → new element when testing mutating tools
6. code_mode: invoke(<modify tool>, ...) → update when testing mutating tools
7. code_mode: invoke("revit_delete_elements", {elementIds:[...], dryRun:true}, pid) → preview delete
8. code_mode: invoke(<export tool>, ...) → file output when testing export
```

Call `describe(name, pid)` first when a tool's arguments are not obvious.

## 7. Multi-host

Goal: routing between Revit and Civil 3D connected at the same time. Civil 3D
runs as `acad.exe` like AutoCAD; the pipe name tells them apart, and `processId`
is the host PID.

```
1. launch_host(hostApp="Revit", filePath=<sample>)
2. launch_host(hostApp="Civil3D", versionNumber="2026")
3. list_hosts → confirm both connected (distinct processId / hostApp)
4. code_mode: search("execute code") → the same names once per host, each with its processId
5. code_mode: invoke("execute_csharp_code", {...}) without processId
   Expected: error that the name matches more than one process
6. Execute on Revit: code_mode: invoke("execute_csharp_code", {...}, revit_pid)
7. Execute on Civil3D: code_mode: invoke("execute_python_code" or "execute_csharp_code", {...}, civil_pid)
8. navigate_history on each host independently, passing that host's processId
```

Large models (over 50 MB) take 30–60 s to open; the `launch_host` timeout allows for it.

## 8. NuGet and PEP 723 packages

Goal: external dependencies resolve in both languages. Both run through
`code_mode` like Scenario 1.

```
# C# — NuGet
execute_csharp_code with: #r "nuget: Newtonsoft.Json, 13.0.3"
Expected: Downloads, compiles, runs

# Python — PEP 723
execute_python_code with:
  # /// script
  # dependencies = ["polars>=1.0"]
  # ///
  import polars as pl
  ...
Expected: Auto-installs polars, executes
```

## 9. Resource templates

Goal: parameterized `resource_template` discovery, a single read, and several
reads in one program. Needs `RevitMcpToolSet` registered
and Snowdon Towers (or similar) open with known element IDs.

```
1. code_mode: search("element", {primitiveType: "resource_template"})
   Expected: hit named revit://element/{elementId}
2. code_mode: read("revit://element/{elementId}", {elementId: <known_wall_id>}, pid)
   Expected: application/json with id, category, level, boundingBox
3. code_mode: search("schedule", {primitiveType: "resource_template"})
   Expected: hit named revit://schedule/{scheduleId}/preview
4. code_mode: read("revit://schedule/{scheduleId}/preview", {scheduleId: <known_schedule_id>}, pid)
   Expected: text/csv with header row + preview rows
5. Several reads (fixed + template) in one code_mode program:
   const caps = await read("revit://toolset/capabilities", null, pid);
   const selection = await read("revit://model/selection", null, pid);
   const element = await read("revit://element/{elementId}", { elementId: <known_id> }, pid);
   return { caps, selection, element };
   Expected: three results in one response
```

Template arguments use the template's parameter names (`elementId`,
`scheduleId`). Catalog names are resolved on every call, so a refreshed catalog
needs no new search.

## 10. Bulk delete warning (dryRun)

Goal: `revit_delete_elements` returns a structured warning and a `dryRun`
preview for bulk delete. The samples use a warning-first policy aligned with
Python, so the call returns a normal result rather than asking for input. Needs
a model with deletable elements, or synthetic IDs in an empty model.

```
1. code_mode: search("delete elements") → revit_delete_elements
2. code_mode: invoke("revit_delete_elements", { elementIds: [<51+ ids>], dryRun: false }, pid)
   Expected: CallToolResult with structured warning, deleted_count=0, short text summary (not empty)
3. code_mode: invoke("revit_delete_elements", { elementIds: [<ids>], dryRun: true }, pid)
   Expected: structured preview (dryRunResults / count), no mutation
```

With `UseStructuredContent=true` the text is one summary line and the full
payload is in `structuredContent`. Return the `CallToolResult` itself to see
both; `code_mode` counts the structured JSON toward the 40,000-character text limit.

## 11. Run a built command (`run_command`)

Goal: `run_command` runs an exact DLL entry through the Command Execution tree,
runs nothing on an unknown entry, and lists and removes roots
([0056](../../../../docs/decisions/0056-mcp-run-command.md), [0057](../../../../docs/decisions/0057-command-execution-shared-by-panel-and-mcp.md)).

Needs Revit open (a document is optional for `BatchTraceLogCmd`). Build the
sample for that year with `dotnet build samples/CSharpDemo -c Debug.Autodesk.<Year>`
and pass the absolute path of `samples/CSharpDemo/bin/Debug.Autodesk.<Year>/CSharpDemo.dll`.

```
1. code_mode: search("run_command") → invoke with
   {path: "<...>\CSharpDemo.dll", entry: "CSharpDemo.BatchTraceLogCmd"}
   Expected: Succeeded with elapsed ms; trace lines in the log pane and host log;
   CSharpDemo.dll appears once in the Command Execution tree, BatchTraceLogCmd marked last executed
2. Same call with entry: "CSharpDemo.NoSuchCmd"
   Expected: error naming path and entry, no suggestions, no new log output
3. {action: "list"}
   Expected: roots include CSharpDemo.dll with CSharpDemo.BatchTraceLogCmd among its entries
4. {action: "remove", path: "<...>\CSharpDemo.dll"}
   Expected: Removed; the root leaves the panel and is not reloaded after a host restart
5. {action: "add", path: "<folder with hello_ipy_script.py>"} twice
   Expected: Added, then AlreadyLoaded; then {path: <folder>, entry: "hello_ipy_script.py"} Succeeded
6. Create later_ipy_script.py in that folder, then run it without add
   Expected: Succeeded (file watcher or reload-on-miss picks it up)
```

Each root change is written to `ExecutionConfig.json` at once, from both the
panel and MCP, so roots survive a host that `scripts/build-host.ps1` stops.

For AutoCAD, use a command DLL you built and pass `entry` as `TypeFullName.MethodName`.

## 12. Register and reload a toolset (`add_tools`)

Goal: `add_tools` registers, reloads after a rebuild, and removes a toolset
([0058](../../../../docs/decisions/0058-mcp-toolsets-shared-by-panel-and-add-tools.md)).

Needs Revit open. Build `samples/McpToolsetDemo -c Debug.Autodesk.<Year>` (it
merges its own MCP SDK, [0019](../../../../docs/decisions/0019-ilrepack-and-polyfill-isolated-alc.md)
S1) and copy the DLL to a scratch folder.

```
1. {path: "<scratch>\McpToolsetDemo.dll"}
   Expected: Added with ping_infrastructure among tools; path in McpRegistryConfig.json at once
2. Next code_mode program: invoke("ping_infrastructure"), then "test_forwarder_calltoolresult"
   Expected: "pong", then "forwarder-spike-ok" (the same program as step 1 reports the tool as not found: the
   daemon has not re-listed yet)
3. Change PingInfrastructure's return value, rebuild, copy over the scratch DLL, repeat step 1
   Expected: Reloaded; the DLL was not locked; the next program returns the new value
4. {action: "remove", path: <same>}, then {action: "list"}
   Expected: Removed; list no longer holds it; a host restart does not reload it
```

## 13. Skills

Goal: a client that supports MCP skills loads each skill, and its instructions work on the host.

```
1. List the server's skills in the client
   Expected: revit-automation, autocad-automation, addin-development
2. Load each one, and one file under references/
   Expected: the text, with no digest error
3. Run the program in SKILL.md of revit-automation on Revit, and of autocad-automation on an AutoCAD-family host
   Expected: isError false and the text it describes
```

Repeat it after a tool, resource, or error text that a skill names has changed.

## Repacked-host toolset identity

Register `McpToolsetDemo` and invoke `test_forwarder_calltoolresult`; the `CallToolResult` must
come back without foreign-type errors. This needs a live host because the MSTest testhost ships
`ModelContextProtocol.Core` as a sibling DLL, so `McpMergedHostIdentityTests` reports Inconclusive
there ([0019](../../../../docs/decisions/0019-ilrepack-and-polyfill-isolated-alc.md)).

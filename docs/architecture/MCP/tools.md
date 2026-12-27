# MCP Tools, Resources, and Skills

## Daemon External Surface (Fixed)

Registered in `source/DevTools.Mcp.Engine/Hosting/McpEngine.cs`. The daemon does **not**
project host tools/resources into `tools/list` / `resources/list`.
`ListChanged` is advertised as `false` for tools and resources.

### Infrastructure Tools

| Tool | Assembly | Description |
|------|----------|-------------|
| `list_hosts` | `DevTools.Mcp.Engine` | One row per running host from the pipe scan: `hostApp`, `processId`, `version`, `connected` |
| `launch_host` | `DevTools.Mcp.Engine` | Launches host; waits up to 10 min for the host session. With `filePath` the host is inferred from the extension; Revit opens the file through `open_document` once connected, Plant 3D does the same, and the other AutoCAD products take it on the command line |
| `read_file_info` | `DevTools.Mcp.Engine` | On-disk Revit/DWG metadata reader |

### Host capabilities

| Tool | Assembly | Backing store | Purpose |
|------|----------|---------------|---------|
| `code_mode` | `DevTools.Mcp.Engine` | in-memory catalog, then the host pipe | JavaScript async function body on Jint. `search` ranks the catalog. `invoke` and `read` call the host. The model receives only the return value. Limits live in `CodeModeLimits`. |

`AddMcp` registers the infrastructure tools and `code_mode` as DI singletons, and the skills through `WithSkillPackages`. `McpEngine.ServeAsync` builds one `McpServerOptions` from them for stdio and the tunnel.

`invoke` returns the host result as JSON text. `code_mode` parses it once when the script returns, so a host image crosses the Daemon without a `CallToolResult` copy. The result byte cap counts base64 text as sent.

`search` does not open a host pipe. Arguments on the tool are `code` and `readOnly` (default false). There is no `id` argument.

**Agent payload knobs (daemon):**

| Tool | Parameter | Default | Purpose |
|------|-----------|---------|---------|
| `code_mode` | `readOnly` | `false` | When true, `invoke` throws unless `ReadOnlyHint` is true |
| `read_file_info` | `detail` | `summary` | `summary` = version/title/link names; `full` = complete on-disk metadata |

### Skills (engine-owned)

| Name | Use |
|------|-----|
| `revit-automation` | Query, change, check, and undo in a live Revit model; documents, cloud models, code rules |
| `autocad-automation` | The same for AutoCAD, Civil 3D, and Plant 3D |
| `addin-development` | The user's own add-ins, scripts, toolsets, and tests in a live host; logs, hangs, crashes |

The files are in `source/DevTools.Mcp.Engine/Skills/<name>/`, embedded in the assembly, and served through the MCP
Skills extension as `skill://<name>/<path>` ([0085](../../decisions/0085-mcp-server-ships-agent-skills.md)). They also
appear in `resources/list`. The engine has no prompts.

---

## Catalogs

`HostSessions` connects to each `DevToolsMcp_*` pipe with an SDK `McpClient`
(`HostSession`), then lists tools/resources/templates into `Catalogs`
keyed by `processId`.

On host `list_changed` notifications, only that process slice is re-listed.
Disconnect removes the slice. External daemon `tools/list` is untouched.

Protocol `2026-07-28` delivers those notifications only on `subscriptions/listen`.
`HostSession` holds that request for the session (`toolsListChanged` and
`resourcesListChanged`) and waits for `notifications/subscriptions/acknowledged`
before the first catalog list. Initialize-handshake sessions (`2025-11-25` and
earlier) still receive the session-wide broadcast; they do not open
`subscriptions/listen`.

When the daemon leaves (restart, kill, or a test client closing), the host's
`PipeEndpoint` cancels the session and the SDK reports the open listen as a
cancelled handler. `SessionLoggerFactory` drops those cancellation
entries once the session is closing; every other handler failure still reaches
the host log.

**Search ranking** (`Catalogs.Search`): the product behavior is in
[`docs/product/mcp.md`](../../product/mcp.md); the accepted ranker and fallback
policy are in [decision 0040](../../decisions/0040-bm25f-search-and-hit-annotations.md).
`search` calls the index from inside `code_mode`.

**Python dynamic toolsets** (`samples/PythonDemo/mcp_toolset`): tool function
parameters use snake_case wire names only (no `Field(alias=)` on params). Do not
register Python and C# toolsets that expose the same tool names simultaneously.

**C# sample templates** (`samples/RevitMcpToolSet`): `ElementResources` registers
`resource_template` entries `revit://element/{elementId}` (`application/json`) and
`revit://schedule/{scheduleId}/preview` (`text/csv`). Agents discover them via
`search(query, {primitiveType: "resource_template"})` and read them with
`read` inside `code_mode`.

---

## In-Host Tools

Registered via DI in host projects and exposed on the host SDK server
(`McpPipeServer` → per-connection `McpServer`). Host prompts are **not** registered.

### Built-in Tools (`IBuiltInMcpTool`)

| Tool | Host | Description |
|------|------|-------------|
| `execute_csharp_code` | Revit + AutoCAD | Compile and run C# with host API context |
| `execute_python_code` | Revit + AutoCAD | Execute inline Python with PEP 723 deps |
| `run_command` | Revit + AutoCAD | Run, add, remove, or list Command Execution roots and entries through `IExecutionOrchestrator` on the UI thread; `run` matches path and entry exactly ([0056](../../decisions/0056-mcp-run-command.md), [0057](../../decisions/0057-command-execution-shared-by-panel-and-mcp.md)) |
| `add_tools` | Revit + AutoCAD | Add, reload, remove, or list MCP toolsets through `McpCatalogStore`; each change rebuilds the host collections and load contexts ([0058](../../decisions/0058-mcp-toolsets-shared-by-panel-and-add-tools.md)) |
| `open_document` | Revit + AutoCAD | Open a model and make it active; each host has its own tool ([0008](../../decisions/0008-document-bridge-startup-dialogs.md)). AutoCAD takes a file; Plant 3D also takes a `Project.xml`, makes that project current, and returns its drawings by part, with those that have no local file under `notOnDisk` (`PlantProject`, Plant 3D 2024 and later; earlier years refuse. `PlantProjectManager` binds `Commands.OpenProjectFileNoPrompt` at run time, because no reference package has it; it runs the sign-in, version check, and sync of Project Manager). It refuses while drawings of the current project are open, and it refuses a project that needs migration, because Plant 3D would ask in a modal dialog. A drawing under a `Project.xml` whose `DocumentServer` is not `Default` (cloud or Vault) never opens by path, because only Project Manager downloads it and checks it out. `readOnly` opens a drawing for viewing. For a drawing of the current cloud project it first runs the download step of Project Manager (`PlantProjectManager`, bound at run time to the non-public `PrjMgrBaseUsrCtrl.DownloadFileWithXrefs`), which gets the latest version and the missing xrefs; a drawing the user checked out keeps its local file. The open command of Project Manager is not used, because it can merge and save a drawing that is out of sync. The message names xrefs whose file is missing. It says when an opened drawing belongs to a project that is not current. In Civil 3D the message names the data shortcut project of the drawing and its data references with a missing or newer source (`CivilDrawing`, read only, Civil 3D 2024 and later). Civil 3D makes the project of an associated drawing current by itself, but only when it is in the current working folder. A missing source shows in `IsReferencedSourceExisting`; `IsReferenceValid` stays true. `DataShortcuts.GetDSProjectId` is not called, because it changes the working folder. Revit takes a file, `RSN://server/model.rvt`, or `cloud://{region}/{projectGuid}/{modelGuid}`; an `Autodesk Docs://` display path carries no ids and is refused. An open conflict on a cloud model keeps the local changes and is named in the message. In Revit, `worksets` names the user worksets to open (`[]` closes all, omitted opens all), and the message says how many are open. The result `path` opens the model again |
| `close_document` | Revit + AutoCAD | Close the active document; `save` (default false) discards changes when false. The result `path` opens it again |
| `navigate_history` | Revit + AutoCAD | Undo/redo navigation |
| `view_screenshot` | Revit + AutoCAD | Active viewport PNG (1280 px / 1280×720) as MCP image content |
| `find_cloud_model` | Revit | Find Autodesk Docs cloud models by project and model name, and return the `cloud://` path that `open_document` takes. `AutodeskAuth` reads the access token from the host's own sign-in session by reflection (undocumented, so a host update can break it); the token goes only to `developer.api.autodesk.com` and is never returned or logged. `CloudCatalog` reads hubs, projects, and folder search from the Data Management API. With at most 5 matches, `WorksharingUtils.GetUserWorksetInfo` adds the user worksets of each workshared model |
| `find_elements` | Revit | Resolve ElementId, UniqueId, and IFC GUID, including `{linkInstanceId}@{inner}` |

### Built-in Resources (`IBuiltInMcpResource`)

| URI | Host | Description |
|-----|------|-------------|
| `revit://model/context` | Revit | Host version, model path, units, levels, phases, active view, links, element counts |
| `revit://model/warnings` | Revit | Active warnings |

### Dynamic Tools (User-Registered)

Loaded from user-configured paths via `McpCatalogStore`:

- **.NET assemblies** — `[McpTool]` via `DotnetMcpAssemblyParser`
- **Python toolsets** — `PythonToolsetParser` / `ToolParser.py`

---

## Schema Ownership

| Surface | How InputSchema is produced |
|---------|-----------------------------|
| Engine tools | SDK `McpServerTool.Create(handler)` — schema from method signature + `[Description]` |
| Host built-in tools (`IBuiltInMcpTool`) | `DescriptorFactory` + SDK tool collection |
| Discovered .NET assemblies (`McpAssemblyParser`) | `McpSchemaBuilder.FromClrType` over MetadataLoadContext parameters |

`JsonSchemaObject` / `JsonSchemaProperty` under `DevTools.Mcp.Catalog` are for **parsing** schemas (UI only).

---

## Call Logging

MCP call observability is **always-on** at protocol boundaries — not optional and not a separate tool.
Serialization uses **`McpJsonUtilities.DefaultOptions`** across daemon and host filters.

| Surface | Attachment | Logger category |
|---------|------------|-----------------|
| Daemon `tools/call` | SDK `CallToolFilters` via `McpEngine.Options` | `DevTools.Mcp.ToolCall` |
| Host `tools/call` / `resources/read` | `McpLogFilters` on host `McpServerOptions` | `DevTools.Mcp.ToolCall` / `DevTools.Mcp.ResourceRead` |

Each call emits a single compact ZLogger line. Engine tools use the MCP
method string `tools/call`:

```text
tools/call ok target=execute_csharp_code durationMs=718 args={"code":"..."} result={...}
resources/read ok target=revit://model/context durationMs=42 result={...}
tools/call ok target=code_mode durationMs=3 args={"code":"..."} result={...}
```

| Token | Meaning |
|-------|---------|
| `tools/call` / `resources/read` | MCP method |
| `ok` / `error` / `timeout` | Outcome |
| `target` | Tool name or resource URI |
| `args` | Protocol JSON arguments (`JsonElement` dictionary via `McpJsonUtilities`) |
| `result` | Serialized `CallToolResult` / `ReadResourceResult` via `McpJsonUtilities` |
| `durationMs` | Wall time |

**Binary content:** when a result includes image/audio blocks, monitor lines omit base64
`Data` and log `type`, `mimeType`, and `length` only (SDK DebuggerDisplay spirit).

Search runs inside `code_mode`; it is not a separate daemon MCP call or monitor target.

`HostSessions` catalog refresh uses structured ZLogger scopes (counts + duration) — no custom
`ActivitySource`. Protocol MCP spans stay with the SDK.
Host SDK protocol chatter (`ModelContextProtocol.*`) is filtered to `Warning` so call logs stay visible.

### MCP Tasks (SDK `Extensions.Tasks`)

`AddMcp()` on the host registers `WithTasks` with the SDK default selector.
The external client talks only to the Daemon. `DevTools.Mcp.Engine/TaskSelection.cs`
is `McpTasksOptions.ExecutionModeSelector`:

| Call | Mode |
|------|------|
| `launch_host` | **Optional** |
| `code_mode` | **Optional** |
| Resource reads and other infrastructure tools | **Synchronous** |

**Required** is unused until clients advertise `io.modelcontextprotocol/tasks`.
Daemon-to-host routing stays synchronous `HostSession.CallToolAsync`;
task polling is client ↔ daemon only.

### ResourceLink pass-through

Host and catalog tool responses may include SDK `ResourceLinkBlock` content (URI + metadata,
no inline payload). `code_mode` returns that block when the program returns it.
Clients that support resource links can resolve URIs themselves; unsupported clients skip the block.

### Structured output (SDK 2.0)

Fixed server tools (`list_hosts`, `read_file_info`) emit
`StructuredContent` manually via `ToolResults` and **do not** set
`UseStructuredContent` on `tools/list` yet — auto `outputSchema` from `JsonElement`
members breaks strict clients (Cursor drops the entire tool list). Host toolsets may
use `UseStructuredContent` where schemas are stable. Structured host tools should
return a domain DTO and let the SDK create `CallToolResult`; direct result construction
is reserved for custom content blocks (images, links, or elicitation). `code_mode`
passes a host `CallToolResult` through when the program returns it.

### JSON policy

| Role | Serializer |
|------|------------|
| Protocol wire, logs, discovery, tool result text | `ToolHelpers.Serialize` / `ToolHelpers.ToElement` (wraps `McpJsonUtilities.DefaultOptions`) |

See [MCP README](README.md) for dual-server vocabulary and DI lifecycle.

### `revit://model/context` collector strategy

Element counts use per-category `FilteredElementCollector.GetElementCount()` — native
count-only queries that do not hydrate elements. `ElementMulticategoryFilter` + iterate
is reserved for cases that need element data, not count-only snapshots.

There is **no TTL cache** on this resource: counts must reflect live document state after
mutations. Latency targets are validated via `.agents/skills/live-host/SKILL.md`
(3× sequential read on Snowdon Towers; warm `durationMs` &lt; 500).

Implementation: `source/DevTools.Mcp.Revit/Resources/RevitModelContext.cs`.

### File logs

See [daemon.md](daemon.md) (`Logging:File` → `%APPDATA%/RevitDevTool/logs/`).

---

## Source Map

| Area | Path |
|------|------|
| Engine tools + skills | `source/DevTools.Mcp.Engine/` |
| Daemon file logging | `source/DevTools.Daemon.Core/Logging/FileLogging.cs` |
| Call-log payload helpers | `source/DevTools.Mcp.Catalog/Hosting/McpLogPayload.cs` |
| Shared MCP hosting (Tasks, filters, idle GC) | `source/DevTools.Mcp.Engine/Hosting/McpEngine.cs`, `InFlightCalls.cs`, `DevTools.Mcp.Catalog/Hosting/McpLogFilters.cs` |
| Tool result helpers | `source/DevTools.Mcp.Catalog/Core/Utils/ToolHelpers.cs` |
| Host pipe server | `source/DevTools.Mcp.Catalog/Transport/McpPipeServer.cs` |
| Schema builder (discovery) | `source/DevTools.Mcp.Catalog/Discovery/McpSchemaBuilder.cs` |
| Schema parse models (UI) | `source/DevTools.Mcp.Catalog/JsonSchemaModels.cs` |
| Daemon process catalog index | `source/DevTools.Mcp.Engine/Hosts/Catalogs.cs` |
| In-host catalog | `source/DevTools.Mcp.Catalog/McpCatalogStore.cs` |
| Built-in host tools / resources | `source/DevTools.Mcp.Revit/`, `source/DevTools.Mcp.Acad/` |
| Built-in execution tools | `source/DevTools.Execution/External/Mcp/BuiltIn/` |

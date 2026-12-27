# MCP Product Contract

External AI clients reach host capabilities through `DevTools.Daemon`.
In-host MCP runtime is shared across registered hosts.

## Behavior

- Daemon owns stdio MCP, gateway, auth, host discovery, and a **fixed** external
  tool and skill surface (`ListChanged = false`).
- The engine tools are `list_hosts`, `launch_host`, `read_file_info`, and
  `code_mode`. `list_machines` is answered by the gateway.
- The Daemon holds host sessions only while the tunnel is online. Signed out or
  offline, it opens no host pipe; `DevTools.Mcp` (stdio) always does.
- `launch_host` returns once the host session is connected (up to 10 min) and, with
  `filePath`, the model is open.
- Host capabilities are **not** projected into daemon `tools/list`. Clients
  use `code_mode(code, readOnly?)`, whose `code` is a JavaScript async function body run on Jint (no host API, files, network, or CLR access).
  Search and dispatch run inside that program:
  - `search(query, {limit, processId, primitiveType})` returns ranked candidates from the in-memory catalog. Treat
    them as options, not an instruction to invoke the first result. Inspect the
    description and call `describe` for the schema when intent or arguments
    are ambiguous. Search is schema-aware lexical retrieval, not a guarantee of
    semantic equivalence. The detailed policy is in
    [decision 0040](../decisions/0040-bm25f-search-and-hit-annotations.md).
  - Specialized capabilities are preferred by default. C# and Python execution
    tools are the fallback when no specialized candidate is sufficiently
    relevant; explicit code-execution queries may surface them directly.
  - `describe` returns the tool declaration as plain JSON; `invoke(name, args,
    processId)` returns the host `CallToolResult` as plain JSON (including image
    and audio blocks); `read` returns the `ReadResourceResult` as plain JSON.
    Field names are the MCP wire names. The model receives only the program's
    return value. `readOnly` defaults to false; when true, `invoke` throws
    unless the tool's `ReadOnlyHint` is true.
  - A script run is limited to 10 seconds of script time per segment between
    host calls, 5,000,000 statements, 128 MiB of memory, and recursion depth
    100 (`CodeModeLimits`). A syntax or runtime error returns as a tool error
    with the message and line.
  - Text over 40,000 characters keeps its start and end. The full text is saved
    under `%TEMP%`, and the return includes that path. Image, audio, and blob
    payloads over 1 MiB are rejected. Ordinary objects and arrays are returned
    as JSON text; `code_mode` does not advertise an `outputSchema`. A returned
    `invoke` result passes through when its text is within the limit, and a
    returned image or audio block, or `read` result, reaches the model as that
    block.
- `execute_csharp_code` and `execute_python_code` descriptions include the
  required entry pattern. From `code_mode`, source is passed as one JavaScript string. Search and invocation locators
  remain inside the Daemon; neither `search_dynamic` nor `invoke_dynamic` is
  an external MCP tool.
- `open_document` opens a model and makes it active. Revit takes a file, `RSN://`, or `cloud://`, and `worksets` limits
  the user worksets that open; `find_cloud_model` finds the `cloud://` path with the account signed in to Revit. AutoCAD
  takes a drawing and `readOnly`. Plant 3D 2024 and later also takes a `Project.xml`. `close_document` discards changes
  unless `save` is true. Both return the path that opens the document again. Details per host:
  [tools](../architecture/MCP/tools.md#built-in-tools-ibuiltinmcptool).
- A Revit dialog that opens during a tool call is answered so that nothing is saved, overwritten, or created as a
  central model, and the host log names it ([execution guard](../architecture/Execution/execution-guard.md)).
- `run_command(action?, path?, entry?)` drives the Command Execution tree, the
  same tree and saved paths as the panel ([0056](../decisions/0056-mcp-run-command.md),
  [0057](../decisions/0057-command-execution-shared-by-panel-and-mcp.md)).
  `path` is a built `.dll` or a script folder (the script root); a single
  script file is rejected so sibling modules resolve from the folder.
  - `run` (default) needs `entry`: the Revit `IExternalCommand` full class
    name, the AutoCAD `CommandMethod` as `TypeFullName.MethodName`, or the
    entry script relative to the folder (`*script.py`, `*_ipy_script.py`,
    `*script.fsx`, `*script.csx`). The path is loaded into the tree if needed;
    on a miss the root is reloaded once. The match is exact and ordinal; an
    unknown entry runs nothing and suggests nothing. The run is a click: the
    DLL loads fresh in a new isolation session and the node becomes "last
    executed" when the run starts, whether it then succeeds or fails. It returns status, message, exception, and elapsed time, with
    the same `[RUNTIME ERROR]` / `[ROLLBACK]` tags as `execute_csharp_code`;
    command output goes to the log.
  - `add` loads `path`, or reads it again when it is already a root (`Added`,
    `Reloaded`, or `CoveredByRoot`). A path that cannot be read returns the
    reason, and its root and saved path stay. `remove`
    drops the root at exactly `path`, `list` returns roots with entries in the
    form `run` accepts (all roots, or the one holding `path`).
  - The tool is destructive. A command that opens a dialog, a window, or a pick
    prompt blocks the call until a person answers it.
- `add_tools(action?, path?)` registers the agent's own MCP toolsets, the same
  toolsets and saved paths as the registry panel
  ([0058](../decisions/0058-mcp-toolsets-shared-by-panel-and-add-tools.md)).
  `path` is a built `[McpTool]` `.dll` that ships its own MCP SDK, or a folder
  with `*mcp.py` files. A failed load returns its reason.
  - `add` (default) registers `path`, or reloads it when it is already
    registered; a rebuilt DLL loads fresh. `reload` reloads every toolset,
    `remove` unregisters exactly `path`, `list` returns paths with tool names
    and resource URIs.
  - Saved paths are written at once. A path that yields no tools is not saved.
  - New or changed tools are callable from the next `code_mode` program, after
    the daemon re-lists the host.
- **MRTR is not a product workflow** ([0027](../decisions/0027-mcp-product-surface.md)).
  The working loop is one `code_mode` program: search, call, and return a projection.
  Execute error tags (`[COMPILATION ERROR]`, `[RUNTIME ERROR]`, `[ROLLBACK]`) are retried inside that program. Destructive
  tools use structured **warning** + `dryRun` (e.g. `revit_delete_elements`), not
  elicitation. A host tool that throws `InputRequiredException` or returns
  `input_required` ends as an error result; do not build agent features on
  elicitation, `ElicitAsync`, or Python `Resolve(Elicit)`.
- `read_file_info` defaults to `detail=summary` for on-disk file peek; pass
  `detail=full` for complete transmission/link metadata. Success responses include
  SDK `StructuredContent` plus compact JSON in `Content` (prefer `StructuredContent`
  for machine parsing).
- `list_hosts` returns `{ hosts: [{ hostApp, processId, version, connected }] }` as `StructuredContent`; `connected` is true when the server holds an MCP session with that host
  (manual path — no `OutputSchema` on `tools/list` until clients accept inferred schemas).
- Agent-facing JSON from `code_mode` results, `read_file_info`, and tool errors
  uses compact SDK `McpJsonUtilities` (not indented pretty-print).
- The server publishes three agent skills through the MCP Skills extension: `revit-automation`,
  `autocad-automation`, and `addin-development`. They are the same on every connection, match the
  tools of that build, and never contact a host. A client without the extension still has complete tool
  descriptions. There are no prompts.
- Two named-pipe protocols stay separate:
  - Pytest/control: `DevTools_{Host}_{Version}_{PID}` (`BridgeMessage`
    length-prefixed frames)
  - MCP: `DevToolsMcp_{Host}_{Version}_{PID}` (newline-delimited JSON-RPC)
- Host SDK server advertises `listChanged` so `HostSessions` can refresh only that
  process catalog; the external daemon collections stay unchanged.
- Call observability is always-on at protocol boundaries. Host in-process MCP logs
  via `McpLogFilters` and `ILogger`; daemon `code_mode` and infrastructure tools
  log the same shape. The daemon also logs each `tasks/*` request and its
  response or error with the request id, `taskId`, and status. Arguments and results are protocol JSON via SDK
  `McpJsonUtilities` (not hash-only summaries). Binary blocks are described by
  type / mime / length — never base64 `Data` on monitor lines.
- MCP Tasks extension (`io.modelcontextprotocol/tasks`) is advertised on the daemon SDK
  server. `TaskSelection` returns **Synchronous** or **Optional** only. `launch_host`
  and `code_mode` are **Optional**. The other infrastructure tools stay synchronous. **Required**
  is unused until clients advertise the tasks extension; it rejects the call before
  the tool runs. Daemon-to-host `tools/call` stays synchronous; task polling is
  client ↔ daemon only.
- `view_screenshot` captures at **1280 px** width (Revit **150 DPI** unchanged;
  AutoCAD 1280×720). Return the `ImageContentBlock` from `code_mode` when the model must see it.

## Related

- Search behavior: [decision 0040](../decisions/0040-bm25f-search-and-hit-annotations.md)
- Proposed semantic-retrieval evaluation: [decision 0044](../decisions/0044-hybrid-tool-retrieval.md)
- Architecture: [`docs/architecture/MCP/README.md`](../architecture/MCP/README.md)
- SDK gaps: [`docs/architecture/MCP/sdk-gap-matrix.md`](../architecture/MCP/sdk-gap-matrix.md)
- Product surface: [`docs/decisions/0027-mcp-product-surface.md`](../decisions/0027-mcp-product-surface.md)
- `run_command`: [`docs/decisions/0056-mcp-run-command.md`](../decisions/0056-mcp-run-command.md)
- `add_tools`: [`docs/decisions/0058-mcp-toolsets-shared-by-panel-and-add-tools.md`](../decisions/0058-mcp-toolsets-shared-by-panel-and-add-tools.md)
- Host pipe (partially superseded): [`docs/decisions/0012-host-mcp-spec-engine.md`](../decisions/0012-host-mcp-spec-engine.md)
- Boundaries (host wire): [`docs/architecture/MCP/platform-boundaries.md`](../architecture/MCP/platform-boundaries.md)
- Workflows: [`docs/architecture/MCP/workflows.md`](../architecture/MCP/workflows.md)

---
name: mcp-live-test
description: >
  Checks the RevitDevTool MCP stack end to end against a live Revit, AutoCAD, or Civil 3D.
  Use after a change to the engine tools, code_mode, the host pipe, a built-in host tool,
  or toolset loading, and when a client lists wrong tools or a live MCP call fails.
---

# MCP Live Test

Goal: show that the changed MCP path works from a client to a live host. The contract is
`docs/product/mcp.md`; usage patterns are in `docs/architecture/MCP/workflows.md`.

A run is done when every scenario you chose shows its expected result, model edits are rolled
back, and the report names the host, the year, and the scenarios you did not run.

## Choose scenarios

Run the ones your change can reach. Run all of them before a release of `daemon` or `addin`.

| You changed | Scenarios |
|-------------|-----------|
| `code_mode`, catalog search, results | 1, 4 |
| `launch_host`, `list_hosts`, sessions, pipe | 1, 7 |
| C# or Python execution, packages | 1, 5, 8 |
| Undo or screenshots | 2, 3 |
| .NET or Python toolset loading | 6, 9, 10, 12 |
| `run_command`, Command Execution tree | 11 |

Steps and expected results: [references/scenarios.md](references/scenarios.md).
Sample models: [references/sample-files.md](references/sample-files.md).
Toolset registration, for 6, 9, and 10: [references/toolsets.md](references/toolsets.md).
Latency and retry targets: [references/measuring.md](references/measuring.md).

## Prepare

1. Build and deploy the target host year. The script stops only that year;
   other running versions stay up.

   ```powershell
   scripts/build-host.ps1 -HostApp Revit -Year 2025
   # or: scripts/build-host.ps1 -HostApp AutoCAD -Year 2026
   ```

   To compile without deploying while that year must stay open:

   ```powershell
   # Revit — pick your year (2022-2027)
   dotnet build source/RevitDevTool/RevitDevTool.csproj -c Debug.Autodesk.2025 -p:DeployAddin=false -p:ILRepackable=false

   # AutoCAD/Civil3D — pick your year (2022-2027)
   dotnet build source/AcadDevTool/ACadDevTool.csproj -c Debug.Autodesk.2026 -p:DeployAddin=false -p:ILRepackable=false
   ```

2. If anything under `source/DevTools.Daemon/`, `source/DevTools.Mcp*/`, or
   `source/DevTools.Ipc/` changed since the last publish, publish the Daemon and `DevTools.Mcp`. The
   publish target stops the running Daemon and deploys to
   `%AppData%\...\RevitDevTool.bundle\Contents\`.

   ```powershell
   dotnet publish source/DevTools.Daemon -c Release -p:DeployDaemon=true
   dotnet publish source/DevTools.Mcp -c Release -r win-x64 -p:DeployMcp=true
   ```

3. Check that the MCP client (Cursor, Claude Code, Codex, GitHub Copilot) points at `DevTools.Mcp.exe` with no arguments. The Native AOT publish needs the Visual Studio C++ tools:

   ```json
   {
     "mcpServers": {
       "revitdevtool": {
         "command": "C:\\Users\\{user}\\AppData\\Roaming\\Autodesk\\ApplicationPlugins\\RevitDevTool.bundle\\Contents\\DevTools.Mcp.exe"
       }
     }
   }
   ```

4. A `DevTools.Mcp` publish breaks the stdio connection, so reconnect MCP in the client:
   Cursor (reload in the MCP panel or restart), Claude Code (`/mcp`), Codex
   (restart the session), GitHub Copilot (reload extensions).

## Call the host from code_mode

`code_mode` takes `code`, the body of an async JavaScript function (run on Jint), and an optional
`readOnly`. Only the program's `return` value comes back. Inside the program:

- `search(query, {limit, processId, primitiveType})` ranks catalog entries
  and returns `name`, `description`, `processId`, `primitiveType`.
  `primitiveType` is `tool` (default), `resource`, or `resource_template`.
- `describe(name, processId)` returns the tool's `inputSchema` and annotations.
- `invoke(name, args, processId)` calls a tool and returns its result `{content, isError}`.
- `read(name, args, processId)` reads a resource or resource template.

Tools and resources are addressed by name or URI. Pass `processId` (from
`list_hosts` or a search hit) whenever more than one host is connected,
because a name that exists on two processes is rejected as ambiguous.
Arguments are a plain JSON object. Calls to one process run
one at a time inside a program.

Source for `execute_csharp_code` or `execute_python_code` is one JavaScript
string. Take the entry pattern from that tool's description:

```javascript
const code = `
<entry pattern from the execute_csharp_code description>
`;
const result = await invoke("execute_csharp_code", { code }, 80740);
return { isError: result.isError, text: result.content.find(block => block.type === "text")?.text };
```

Return a projection for text, or return the image or audio block /
`read` result itself when the model must see it. Text over 40,000
characters is cut to its start and end, and the reply names the file holding
the full text.

The scenarios use a short form: `code_mode: invoke(...)` means one
`code_mode` program that makes that call and returns its result.

Run mutating calls on one host one at a time. A document round trip is `open_document`, then
`close_document`; `save` defaults to false and discards the changes.

Before you close an AutoCAD-family host that you started, call `close_document` for each open
drawing, `Drawing1.dwg` included. A host that closes with a changed drawing open waits on the
save dialog.

## Troubleshooting

| Symptom | Cause and fix |
|---------|---------------|
| Build fails on locked DLLs | The host year is running. Use `scripts/build-host.ps1`, which stops that year first. |
| `list_hosts` empty after a host rebuild | The add-in may have thrown at startup. Read the newest `%APPDATA%\RevitDevTool\{Year}\Logs\crash_*` before suspecting MCP or the Daemon ([logs](../../../docs/agents/verification.md#diagnostic-logs)). |
| Tools gone after a Daemon publish | The publish stopped the running Daemon; reconnect MCP in the client. |
| Registry change has no effect | Restart the host. |
| Client shows tools other than the four engine tools | Its tool schema cache is stale after a Daemon publish. Trust the live `tools/list` (`code_mode` takes `code` and `readOnly`) and force a full MCP reconnect. |
| `code_mode` says a name matches more than one process | Two connected hosts expose that name. Pass `processId`. |

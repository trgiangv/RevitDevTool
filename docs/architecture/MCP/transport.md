# Transport Modes

`DevTools.Mcp` (stdio) and the Daemon (gateway) are two independent transport modes for external MCP clients.
Separately, each host listens on two pipes that must not be mixed.

```mermaid
flowchart LR
    subgraph Stdio Mode
        Client1["MCP client<br/>Claude Desktop / Cursor"]
        Daemon1["DevTools.Mcp<br/>stdio MCP server, Native AOT"]
        Client1 <-->|stdin/stdout| Daemon1
    end

    subgraph Gateway Mode
        Client2["AI client<br/>ChatGPT / Perplexity"]
        Gateway["McpGateway<br/>Cloudflare Workers"]
        Daemon2["DevTools.Daemon (tray)<br/>WebSocket tunnel"]
        Client2 -->|"POST /mcp<br/>Streamable HTTP"| Gateway
        Gateway <-->|"WebSocket<br/>NDJSON frames"| Daemon2
    end

    subgraph HostPipes
        Daemon1 --> McpPipe["DevToolsMcp_* SDK NDJSON"]
        Daemon2 --> McpPipe
        PytestClient["pytest and test runner"] --> PytestPipe["DevTools_* test pipe"]
        McpPipe --> HostWire["McpPipeServer + SDK McpServer"]
        PytestPipe --> PytestServer["DevToolsPipeServer"]
    end
```

| Mode | Trigger | Transport | Use case |
|------|---------|-----------|----------|
| **Stdio** | The client starts `DevTools.Mcp.exe` with no arguments | Direct `StreamServerTransport` on process stdin/stdout | Local MCP clients |
| **Gateway** | Auto on sign-in (tray host only) | Outbound WebSocket to Cloudflare relay | Remote AI clients |

## Dual host pipes

| Pipe | Message format | Owner |
|------|----------------|-------|
| `DevTools_{Host}_{Version}_{PID}` | Length-prefixed `BridgeMessage` | `DevToolsPipeServer` |
| `DevToolsMcp_{Host}_{Version}_{PID}` | Newline-delimited JSON-RPC, MCP `2026-07-28` | `McpPipeServer` + per-connection `McpServer` |

The daemon control pipe is a third listener in the Daemon process. It has no reply.
See [0043](../../decisions/0043-ipc-shared-infrastructure-separate-protocols.md).

Do not multiplex SDK frames onto the test pipe (or the reverse).

## Stdio Mode

When an AI client starts `DevTools.Mcp.exe` (no arguments, Native AOT, [0083](../../decisions/0083-daemon-and-mcp-stdio-native-aot.md)), a **new process** runs the MCP server on stdin/stdout. It composes `McpEngine`, `HostSessions`, and `HostScanService` (`AddMcp().AddHostScan()`) from `DevTools.Mcp.Engine` and finds the `DevToolsMcp_*` host pipes itself.

Key properties:
- No tray, tunnel, auth, control pipe, single-instance mutex, or Velopack hook. The Daemon does not need to run.
- The process exits when the client closes stdin, and with exit code 0 when the named event `DevToolsMcp_Shutdown` (`IpcConstants.McpShutdownEvent`) is set. It first waits up to 3 s for tool calls in flight. The Daemon sets the event before a Velopack apply (Phase 5); clients reconnect.
- Logs go to the shared `%APPDATA%/RevitDevTool/logs/` folder, never stdout (the protocol). A fatal error is written to stderr and the exit code is 1.
- `code_mode` runs JavaScript on Jint; `read_file_info` reads DWG and Revit files, not DXF.
- External tool and skill surface is fixed (`ListChanged = false`).
- Environment variable `REVITDEVTOOL_MCP_SHUTDOWN_EVENT` replaces the event name (tests use it so they never stop a real session).

Third-party warnings of the AOT publish (Jint, ACadSharp) are listed in `tests/DevTools.Mcp.Tests/aot.known.txt`; each line names a test that runs the AOT exe against JIT ([code-rules.md](../../agents/code-rules.md#native-aot)).

## Gateway Mode

Outbound WebSocket connection to the McpGateway (Cloudflare Workers + Durable Objects):

1. `TunnelClient` connects to `wss://<gateway>/tunnel` with Bearer token
2. Sends `register` frame with `machine_id`, `machine_name`, `host_apps`
3. Wraps WebSocket frames as NDJSON streams via custom adapters
4. Runs full MCP server over that transport
5. Auto-reconnects with exponential backoff on failure
6. Sends periodic `heartbeat` frames with updated `host_apps`

## Multi-Machine Routing

One user can have Daemons on multiple machines connected to the same Gateway. The Gateway's Durable Object maintains a `Map<machine_id, WebSocket>`:

- **Register** → Daemon sends `machine_id` and `host_apps`. Every machine publishes the same tools, skills, and resources
- **Connection requests** (`initialize`, notifications, `tools/list`) → any live machine. The gateway adds `list_machines` and a `machineId` argument to the `tools/list` result. Daemon tool methods do not take `machineId`
- **`list_machines`** → answered by the gateway from its live tunnels
- **`tools/call`** → gateway reads `arguments.machineId`, then removes it and forwards the call. One live machine needs no id. A missing or unknown id returns a tool result with `isError: true` and the live machines
- **Dynamic invoke** → `processId` inside `code_mode` belongs to the machine named by `machineId`

# MCP Integration Architecture

Model Context Protocol integration lets external AI clients (Claude Desktop, Cursor, ChatGPT, Perplexity, etc.) talk to running host applications through the standalone **DevTools.Daemon** and an in-host **SDK `McpServer`** on the MCP named pipe (`DevToolsMcp_*`, protocol `2026-07-28`).

The stack is host-agnostic. The Daemon discovers pipes through `HostSessions`
and builds a per-process **`Catalogs`** index. Its fixed external surface
contains infrastructure tools and `code_mode`; host capabilities remain in the
catalog and are searched and invoked from inside that program.

Last updated: 2026-10-22

## Vocabulary

| Term | Meaning | Do not call it |
|------|---------|----------------|
| **Engine** | `McpEngine` in `DevTools.Mcp.Engine`, served by `DevTools.Mcp` (stdio) or `DevTools.Daemon` (gateway); AI client talks here | Daemon MCP Server |
| **Host MCP Server** | SDK `McpServer` per pipe connection inside Revit/AutoCAD | daemon |
| **HostSessions** | Daemon-side pipe poll + `McpClient` sessions + `Catalogs` | `HostBroker`, `ConnectedHostCatalog`, `ProcessSessions` |
| **Catalogs** | In-memory index of tools/resources per connected `processId` (daemon) | `McpCatalogStore` |
| **McpCatalogStore** | In-host registry (`RegisteredTool` / `RegisteredResource` / `RegistryCatalog`) | `Catalogs` |
| **CatalogId** | Daemon-internal locator used to resolve a catalog item; not returned by `search` | `capabilityId`, `hostInstanceId` |
| **App container** | Real `IServiceCollection` / `IHost` for Daemon or host add-in | temp `ServiceProvider` in options builders |
| **Shared server features** | Tasks + call-log filters on daemon `McpServerOptions` | host-only logging |
| **Protocol JSON** | `McpJsonUtilities.DefaultOptions` | parallel custom options |
| **Tool text JSON** | `McpJsonUtilities.DefaultOptions` via `ToolHelpers` | indented / pretty-print |

## Dual-server flow

```mermaid
flowchart LR
  subgraph external [External AI client]
    Client[MCP Client]
  end

  subgraph daemonProc [DevTools.Daemon]
    DaemonSrv[Daemon McpServer]
    Program[code_mode / ScriptRunner]
    Sessions[HostSessions]
    Catalog[Catalogs]
  end

  subgraph hostProc [Host app process]
    HostSrv[Host McpServer per connection]
    Store[McpCatalogStore]
    Sources[IMcpSource backends]
  end

  Client -->|"stdio or gateway"| DaemonSrv
  DaemonSrv -->|"code_mode"| Program
  Program -->|"search"| Catalog
  Program -->|"invoke / read"| Sessions
  Sessions -->|"catalog refresh"| Catalog
  Sessions -->|"DevToolsMcp pipe"| HostSrv
  HostSrv --> Store
  HostSrv --> Sources
```

- **Engine:** fixed tools/prompts in `McpEngine`, `ListChanged = false`; host capabilities are not projected into `tools/list`.
- **Host MCP Server:** `McpPipeServer` accepts connections; each connection gets `McpServer.Create(StreamServerTransport, …)` with tools/resources from `McpServerCollections`.
- **`invoke` / `read`:** JavaScript in `code_mode` runs on Jint and reaches `CodeModeGlobals`, which resolves a catalog item, then uses `HostSession` to call the host pipe. `search` reads the in-memory index and does not open a pipe.

## DI and lifecycle

Each process has one **app container** (Daemon `AppHostBuilder` or host `AddExecutionServices`). MCP feature registration happens once there.

| Service | Lifetime | Job |
|---------|----------|-----|
| `IMcpTaskStore` / `InMemoryMcpTaskStore` | Singleton | SDK Tasks extension (daemon) |
| `IHostSessions` → `HostSessions` | Singleton | Session registry + `Catalogs` |
| `HostScanService` (stdio) / `TunnelSessions` (Daemon) | Hosted service | Runs `HostSessions.RunAsync`: 2s poll → connect/disconnect `HostSession`. The Daemon runs it only while the tunnel is online |
| `IMcpPipeScanner` | Singleton | OS scan for `DevToolsMcp_*` (no connect) |
| `IHostLaunchService` | Singleton | Start host OS process (not MCP session) |
| `McpEngine` | Singleton | Daemon `ToolCollection` / `PromptCollection` |
| `McpCatalogStore`, `IMcpSource` backends | Singleton | In-host catalog + invoke |
| `McpPipeServer` | HostedService | Host MCP pipe accept loop |
| `McpServer` (host) | Per pipe connection | `PipeEndpoint` — not in root DI |
| `StdioService` / `TunnelHostedService` | HostedService | `DevTools.Mcp` / Daemon transport sessions |

**Session lifecycle:** `HostScanService` (stdio) or `TunnelSessions` (Daemon, only while the tunnel is `Connected`) drives `HostSessions.RunAsync` (2s). When the loop stops, every session closes. New pipe → `HostSession.ConnectAsync` → catalog list into `Catalogs`. Pipe gone or client completion → remove session and catalog slice; a pipe that is still discovered is connected again on the next poll. `launch_host` starts the OS process; discovery opens the MCP session when the host pipe appears, and `HostSessions.Changed` wakes `launch_host` at once instead of on its next 500 ms poll.

**Host pipe:** `McpPipeServer` uses SDK `StreamServerTransport` over the named pipe (newline-delimited JSON-RPC, full MCP session including `initialize`). The pipe allows `NamedPipeServerStream.MaxAllowedServerInstances`, so every open `DevTools.Mcp` process, the Daemon, and pytest can hold a session at once.

Composition: **`DevTools.Daemon`** (external surface, process discovery, auth, UI), **`DevTools.Mcp.Catalog`** (host pipe server, catalog store, protocol keys, hosting), **`DevTools.Execution`** (`IMcpSource` backends under `External/Mcp/`), **`DevTools.Mcp.Revit`** / **`DevTools.Mcp.Acad`** (built-in tools). Former split assemblies (`DevTools.Mcp.Core`, `.Client`, `.Server`, `.Adapter`) are folded into these; namespaces such as `DevTools.Mcp.Core.*` remain under `DevTools.Mcp.Catalog/Core/`.

## JSON serialization

Policy: [0031](../../decisions/0031-daemon-json-source-gen.md) — source-gen JSON on Daemon wires. UI and Native AOT: [0083](../../decisions/0083-daemon-and-mcp-stdio-native-aot.md).

| Layer | Serializer |
|-------|------------|
| MCP SDK protocol types | `ToolHelpers.ProtocolOptions` (`McpJsonUtilities.DefaultOptions`) |
| Daemon infrastructure tool DTOs | `McpToolJson.Options` / `McpServerJsonContext` |
| Control pipe, settings.json, pytest framing, MTP `testing/*` | Dedicated context per wire — see 0031 |

## Documentation

| Document | Contents |
|----------|----------|
| [SDK gap matrix](sdk-gap-matrix.md) | Living map vs the pinned `ModelContextProtocol` SDK |
| [JSON (0031)](../../decisions/0031-daemon-json-source-gen.md) | Source-gen JSON on Daemon wires |
| [Platform boundaries](platform-boundaries.md) | Layer ownership, toolset loading, error hop; no MRTR ([0027](../../decisions/0027-mcp-product-surface.md)) |
| [Daemon](daemon.md) | Architecture, lifecycle, auth, control pipe API |
| [Transport](transport.md) | Stdio mode, Gateway WebSocket, dual pipe protocols |
| [Tools](tools.md) | Fixed daemon surface, Catalogs, in-host primitives |
| [Search policy (0040)](../../decisions/0040-bm25f-search-and-hit-annotations.md) | Accepted search and fallback behavior |
| [Hybrid retrieval evaluation (0044)](../../decisions/0044-hybrid-tool-retrieval.md) | Proposed semantic-retrieval evaluation; no production change |
| [In-Host Runtime](in-host-runtime.md) | Host SDK server, registry flow, `IMcpSource` |
| [Workflows](workflows.md) | Practical AI agent patterns |
| [Flow audit (historical)](../../decisions/0039-mcp-flow-audit-sdk-reuse-and-vocabulary.md) | Historical protocol and vocabulary rationale |

## Source Map

| Area | Path |
|------|------|
| Daemon composition/UI, auth, transports, external MCP | `source/DevTools.Daemon/` (`Mcp/`) |
| Host catalog, pipe server, protocol keys, SDK collections | `source/DevTools.Mcp.Catalog/` |
| Built-in execute tools + `IMcpSource` backends | `source/DevTools.Execution/External/Mcp/` |
| Revit / AutoCAD built-in MCP tools | `source/DevTools.Mcp.Revit/`, `DevTools.Mcp.Acad/` |
| Offline metadata | `source/DevTools.FileMetadata.*` |
| Pytest/control pipe | `source/DevTools.Ipc/`, `source/DevTools.Execution/External/DevToolsPipeServer.cs` |
| Gateway relay | Separate repo: `McpGateway` |

`McpSpecKeys` (`Tool`, `Resource`, `Result` — flat, no `Host`/`Daemon` nesting) lives in `DevTools.Mcp.Catalog/Core/Protocol/`. The daemon exposes `code_mode` and infrastructure tools; host catalog names are not daemon wire tools.

## Verification

- `tests/DevTools.Daemon.Core.Tests` — Core services (auth, tunnel, control pipe, settings, logging, host composition) and the Native AOT proof of Core.
- `tests/DevTools.Daemon.Tests` — headless Avalonia views and tray, `DesktopHost`, the Daemon AOT publish, and architecture checks.
- `tests/DevTools.Mcp.Engine.Tests` — `code_mode`, task selection, task log filter, catalog id/resolver.
- `tests/DevTools.Mcp.Catalog.Tests` — store, parsers, toolset isolation, host pipe harness.
- `tests/DevTools.Mcp.Adapter.Tests` — SDK host pipe integration (name retained).
- `tests/DevTools.Mcp.Server.Tests` / `Client.Tests` / `Core.Tests` — engine tool list, host sessions, and catalog contracts.
- `tests/DevTools.Execution.Mcp.Tests` — `McpConnectTracker`, `McpCallFilter`, connect metrics.
- Live-host smoke: `.agents/skills/mcp-live-test/SKILL.md`.

## Related

- `docs/product/mcp.md`
- `docs/agents/mcp-pytest-bridge.md`
- `docs/architecture/Execution/README.md`

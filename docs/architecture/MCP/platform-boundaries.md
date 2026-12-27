# MCP platform boundaries

Which layer owns which part of the MCP stack, and what crosses each hop.
Product behavior: [`docs/product/mcp.md`](../../product/mcp.md). Scope policy:
[0027](../../decisions/0027-mcp-product-surface.md).

## Topology

```text
External AI client
  │  tools/call: list_hosts | launch_host | read_file_info | code_mode
  ▼
DevTools.Mcp (stdio) or DevTools.Daemon (gateway tunnel)
  │  both serve McpEngine from DevTools.Mcp.Engine
  │  HostSessions: one SDK McpClient per host pipe
  │  Named pipe: DevToolsMcp_{Host}_{Version}_{PID}
  ▼
Host process (Revit / AutoCAD)
  McpPipeServer → SDK McpServer per connection → IMcpSource backends
```

External clients never see host tool names in `tools/list`. They search, inspect,
and call them from a `code_mode` program:

```text
code_mode program: invoke(name, args, processId)
  → HostSession.CallToolAsync(CallToolRequestParams)
  → host tools/call (SDK McpServer, McpCallFilter)
  → BuiltInSource | DotnetSource | PythonSource
```

## Layer responsibilities

| Layer | Owns | Does not own |
|-------|------|--------------|
| `DevTools.Mcp.Engine` | The four engine tools, prompts, `HostSessions`, `Catalogs` and its search, `code_mode` | Transport, auth, host tool execution |
| `DevTools.Mcp`, `DevTools.Daemon` | Stdio; gateway tunnel, auth, and tray | Tool behavior |
| `DevTools.Mcp.Catalog` | Host pipe server, `McpCatalogStore`, discovery, toolset load contexts, `McpSpecKeys`, host `McpLogFilters` | Auth, gateway, `code_mode` |
| `DevTools.Execution` (`External/Mcp/`) | `IMcpSource` backends, built-in execute tools, `McpConnectTracker`, `McpCallFilter` | Catalog search |
| `DevTools.Mcp.Revit` / `.Acad` | Host built-in tools and resources | Transport |
| `samples/*` | Business logic, structured output, product policies | Transport, toolset loading |

Rules:

1. The engine reads tool and resource metadata from host list results only; it infers nothing at run time.
2. Host results are not re-wrapped. `HostSession.CallToolAsync` keeps the `tools/call` result as JSON text and hands it to the script.
3. Isolated .NET toolsets cross the load context as SDK-contract JSON. There is no second content-block model.
4. A host failure becomes an error result in `McpCallFilter`.

## Request and result types

SDK `CallToolRequestParams` is the shared request DTO, and the SDK server deserializes `tools/call`.

| Layer | Type | Role |
|-------|------|------|
| `DevTools.Mcp.Catalog` | `RequestFactory.ToToolContext` | params → SDK `RequestContext` for .NET toolsets |
| `DevTools.Mcp.Catalog` | `ResultBridge.ToHostCallToolResult` | toolset object → host `CallToolResult` |
| Python backend | private request and result operations | host request → embedded Python bridge JSON → result |

The in-host catalog is `McpCatalogStore`; the UI injects it directly
(`CatalogChanged`, `ReloadAsync`). The engine's index over connected hosts is `Catalogs`.

## Dispatch by backend

`IMcpSource` routing uses `RegisteredTool.Binding.SourceKind` (`PrimitiveBinding`):

| Backend | Invoke mechanism | Identity |
|---------|------------------|----------|
| Built-in C# (`BuiltInSource`) | Direct `IBuiltInMcpTool` call | Same assembly as the host |
| .NET toolset (`DotnetSource`) | Cached SDK `McpServerTool`, then `ResultBridge` | Isolated load context |
| Python toolset (`PythonSource`) | `PythonExecutor` and `ToolInvoke.py` | Interpreted |

.NET toolset tools run on the host thread and must finish synchronously. An
incomplete task fails with `NotSupportedException`.

## Toolset load boundary

Isolated .NET toolsets load through `McpAssemblyContext`, whose
`McpAssemblyIsolationPlan` uses the shared `DevTools.AssemblyIsolation` session.
Code lives in `source/DevTools.Mcp.Catalog/Isolation/`.

Metadata-only discovery takes explicit dependency roots from runtime composition,
as files or directories. A missing explicit path fails that provider's load.
Host-specific assemblies therefore belong in composition, not in the saved
registry configuration or in parser paths.

Toolsets ship their own MCP SDK ([0019](../../decisions/0019-ilrepack-and-polyfill-isolated-alc.md)
decision 7, S1). A return value that is the toolset SDK's protocol type is written
with that SDK's serializer (`Isolation/ToolsetProtocolJson`), and
`ResultBridge.ToHostCallToolResult` reads the JSON back as the host
`CallToolResult`. Any other result passes through unchanged.

| Toolset returns | Host wire |
|-----------------|-----------|
| `CallToolResult` (text, structured, image, resource link) | The same content after the JSON bridge |
| Plain `object` / `string` | Built by the SDK tool |
| `InputRequiredException` | Error result (see below) |

## Input requests (MRTR)

Multi-round tool results are not supported
([0027](../../decisions/0027-mcp-product-surface.md)); destructive tools use a
structured warning and `dryRun`.

| Where | What happens |
|-------|--------------|
| .NET toolset or built-in throws `InputRequiredException` | `McpCallFilter` returns an error result |
| Python toolset returns `input_required` | `PythonSource` returns "Input required is not supported on the host." |
| Some other host sends `input_required` on the pipe | The SDK client has no elicitation handler, so the call fails with its error |

`tests/DevTools.Execution.Mcp.Tests/McpCallFilterTests.cs`,
`tests/DevTools.Mcp.Catalog.Tests/PythonToolsetMrtrBridgeTests.cs`, and
`tests/DevTools.Mcp.Client.Tests/HostSessionIntegrationTests.cs` cover the three rows.

## Structured output

| Surface | `StructuredContent` | Text `Content` |
|---------|---------------------|----------------|
| `list_hosts`, `read_file_info` | Full payload | Compact mirror |
| `code_mode` | None of its own; a returned `invoke` result passes through | Return value as text |
| Host toolsets | Full payload when `UseStructuredContent=true` | Generated by the SDK |

Serialization on every hop is `McpJsonUtilities.DefaultOptions`. Logs record the type
and length of binary blocks, not their data.

## Operator configuration

.NET toolset paths live in
`%AppData%\RevitDevTool\{Year}\Settings\McpRegistryConfig.json` (`dotnetToolsetPaths`),
one file per host year. Register one of two toolsets that expose the same `revit_*` names.

## Verification

```powershell
dotnet run --project tests/DevTools.Mcp.Catalog.Tests/DevTools.Mcp.Catalog.Tests.csproj -- --filter ResultBridgeTests
dotnet run --project tests/DevTools.Execution.Mcp.Tests/DevTools.Execution.Mcp.Tests.csproj -- --filter DotnetSourceInvokeTests
dotnet run --project tests/DevTools.Mcp.Client.Tests/DevTools.Mcp.Client.Tests.csproj -- --filter HostSessionIntegrationTests
```

Live checks: `.agents/skills/mcp-live-test/SKILL.md`. SDK feature coverage:
[sdk-gap-matrix.md](sdk-gap-matrix.md).

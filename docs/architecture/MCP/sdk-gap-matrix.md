# MCP C# SDK gap matrix

How the DevTools stack uses the `ModelContextProtocol` SDK (version pin: `McpVersion`
in `Directory.Packages.props`; protocol `2026-07-28`). Scope policy:
[0027](../../decisions/0027-mcp-product-surface.md): external clients use only the four
engine tools, and the host pipe runs an SDK `McpServer` per connection
([0039](../../decisions/0039-mcp-flow-audit-sdk-reuse-and-vocabulary.md)).

| Symbol | Meaning |
|--------|---------|
| ✅ | Used, covered by tests or the live checklist |
| ⏸ | Left out on purpose |
| ❌ | Not supported |

## Server capabilities

| SDK / spec capability | Status | Notes |
|-----------------------|--------|-------|
| `tools/list` + `listChanged` | ✅ | Host only; the engine list is fixed (`ListChanged = false`) |
| `resources/list` + templates | ✅ | Host catalog, reached with `search` and `read` in `code_mode` |
| `resources/subscribe` | ⏸ | Too noisy on a live model |
| `prompts/list`, `prompts/get` | ❌ | Removed: no client used them, and skills hold the workflow ([0085](../../decisions/0085-mcp-server-ships-agent-skills.md)) |
| Skills extension | ✅ | Engine only, three embedded skills (0085) |
| Apps extension (`ui`) | ⏸ | A UI binds to a tool in `tools/list`, where host tools are not (0085) |
| `completions` | ⏸ | Low value when calls go through `code_mode` |
| Progress notifications | ⏸ | Not forwarded from hosts (0027 non-goal) |
| MCP Tasks extension | ✅ | `launch_host` and `code_mode` are Optional, everything else Synchronous |
| Input requests (MRTR), elicitation | ❌ | A host tool that asks for input ends as an error; see [platform-boundaries.md](platform-boundaries.md#input-requests-mrtr) |

## `tools/call` results

| Feature | Status | Notes |
|---------|--------|-------|
| Text, image, audio, embedded resource, resource link blocks | ✅ | Kept as sent from host to `code_mode` |
| `ToolUse` / `ToolResult` blocks | ⏸ | Sampling only |
| `StructuredContent`, `IsError`, `Meta` | ✅ | Kept as sent |
| `OutputSchema` on engine tools | ⏸ | An inferred schema makes some strict clients drop the whole tool list |
| `UseStructuredContent` on host toolsets | ✅ | Where the schema is stable |

## Resources

| Feature | Status | Notes |
|---------|--------|-------|
| Fixed URIs | ✅ | Model context, warnings |
| Templates | ✅ | `revit://element/{elementId}`, `revit://schedule/{scheduleId}/preview` in the sample toolset |
| `listChanged` | ✅ | `HostSessions` re-lists that process |

## Our own patterns

| Pattern | Why |
|---------|-----|
| `code_mode` | One tool that searches and calls the host catalog, so the client list stays short |
| `ResultBridge` + `ToolsetProtocolJson` | A toolset carries its own SDK, so its results cross as JSON ([0019](../../decisions/0019-ilrepack-and-polyfill-isolated-alc.md) S1) |

## Related

- [platform-boundaries.md](platform-boundaries.md): layers and load contexts
- [tools.md](tools.md): tool inventory
- [`docs/product/mcp.md`](../../product/mcp.md): external behavior

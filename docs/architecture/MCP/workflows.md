# MCP Workflow Patterns

Practical patterns for agents using RevitDevTool's fixed Daemon MCP surface.
Host tools are discovered and called from a JavaScript program sent to `code_mode`.

## Search, inspect, and invoke

`search` returns ranked candidates from the in-memory catalog. Choose a
candidate based on the task and its description; inspect its schema before
building arguments when necessary. Do not invoke the first result blindly.

```javascript
const candidates = await search("find walls by category", { processId: 80740 });
const selected = candidates.find(match => match.name === "revit_find_elements");
const tool = await describe(selected.name, selected.processId);
return { name: selected.name, inputSchema: tool.inputSchema };
```

After checking the schema and arguments, call the capability inside the same
program:

```javascript
const args = { filters: { filters: [{ type: "category", names: ["Walls"] }] } };
return await invoke("revit_find_elements", args, 80740);
```

`search` and `describe` use the Daemon catalog and do not open a host
pipe. `invoke` crosses the pipe to call a tool. Generic C# and Python
execution are fallback capabilities; use them when no suitable specialized
tool exists, or when execution is explicitly requested. See the search policy
in [decision 0040](../../decisions/0040-bm25f-search-and-hit-annotations.md).

## Read resources

Search with `primitiveType: "resource"` or `"resource_template"`, then call
`read` with the selected name and process id. Resource reads do not use
`invoke`.

```javascript
const matches = await search("model context", { processId: 80740, primitiveType: "resource" });
return await read(matches[0].name, null, matches[0].processId);
```

## Verify and recover

Use `view_screenshot` to inspect visual results and `navigate_history` to undo
or redo host operations. Discover those host tools through `search`, then
inspect and invoke them like other capabilities. Read `revit://model/context`
before model operations when current document state matters.

```mermaid
flowchart LR
    A[Task] --> B[search]
    B --> C[Inspect candidate and schema]
    C --> D[invoke or read]
    D --> E{Result correct?}
    E -->|Yes| F[Return a concise projection]
    E -->|No| G[Inspect error or model state]
    G --> H[Undo if needed]
    H --> C
```

## Multiple host instances

Use `list_hosts` to identify connected process ids. Pass `processId` to
`search`, `describe`, `invoke`, or `read` when the target
host must be explicit. The Daemon does not add host tools to `tools/list`; the
external surface remains fixed.

## Related

- Product contract: [`docs/product/mcp.md`](../../product/mcp.md)
- Search behavior: [decision 0040](../../decisions/0040-bm25f-search-and-hit-annotations.md)
- Proposed hybrid-retrieval evaluation: [decision 0044](../../decisions/0044-hybrid-tool-retrieval.md)
- Daemon architecture: [README](README.md)
- In-host dispatch: [`docs/architecture/Execution/mcp-dispatch.md`](../Execution/mcp-dispatch.md)

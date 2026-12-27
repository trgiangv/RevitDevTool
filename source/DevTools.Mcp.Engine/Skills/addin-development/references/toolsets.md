# MCP toolsets

A toolset adds tools and resources that agents call through `code_mode`, beside the built-in ones.

## .NET

A class library for the host year that references the `ModelContextProtocol` package, version 2.5.0, and keeps it
beside the DLL. Do not set `ExcludeAssets="runtime"`: the host does not lend its own copy.

For 2025 and 2026 the project targets `net8.0-windows`. The build then warns that some packages do not
support net8; the toolset still runs, and `<SuppressTfmSupportBuildWarnings>true</SuppressTfmSupportBuildWarnings>` hides
the warnings. Declare tools with attributes only: on net8, code that calls `McpServerTool.Create` or
`AIFunctionFactory.Create` itself fails with `MissingMethodException`.

```csharp
using System.ComponentModel;
using ModelContextProtocol.Server;

[McpServerToolType]
public static class RoomTools
{
    [McpServerTool(Name = "count_rooms", ReadOnly = true)]
    [Description("Count the rooms on a level of the active model.")]
    public static object CountRooms([Description("Exact level name.")] string level)
    {
        return new { level, count = 0 };
    }
}
```

## Python

A folder with one entry file named `*mcp.py`. Dependencies go in the header of that file.

```python
# /// script
# dependencies = ["polars"]
# ///
from mcp.server.mcpserver import MCPServer

mcp = MCPServer("Room tools")

@mcp.tool()
def count_rooms(level: str) -> dict:
    """Count the rooms on a level of the active model."""
    from RevitDevTool.Core import RevitContext
    doc = RevitContext.ActiveDocument
    return {"document": doc.Title, "level": level}
```

## Write tools that agents find

- The name, the description, and the parameter descriptions are what `search` reads. Use the words a user
  would type.
- Set `ReadOnly` or `Destructive` truthfully. `code_mode` with `readOnly` blocks every tool that is not
  marked read-only.
- Return small structured data. For a destructive tool, add a `dryRun` parameter that returns the
  preview.
- Do not register two toolsets that use the same tool names in one host.

## Register and reload

```javascript
return await invoke("add_tools", { path: "C:/work/RoomTools/bin/Debug/RoomTools.dll" }, processId);
```

- `path` is the built `.dll` or the Python folder. The result lists the tools, or gives the reason
  the load failed.
- After a rebuild or an edit, call it again with the same `path`. The DLL is not locked.
- New and changed tools are callable from the **next** `code_mode` program, not from the same one.
- `action: "list"` shows the registered toolsets, `"remove"` unregisters one, `"reload"` loads all again.
- The registration is saved for that host product and year.

# Toolset registration

Build the toolsets:

```powershell
# .NET Toolset for Revit
dotnet build samples/RevitMcpToolSet/RevitMcpToolSet.csproj -c Release.Autodesk.2025

# Python Toolset (no build needed — interpreted)
# Revit: samples/PythonDemo/mcp_toolset/
# AutoCAD: samples/PythonDemo/mcp_acad_toolset/
```

Register them in `%AppData%\RevitDevTool\{Version}\Settings\McpRegistryConfig.json`:

```json
{
  "dotnetToolsetPaths": [
    "C:\\Users\\{user}\\source\\repos\\RevitDevTool\\samples\\RevitMcpToolSet\\bin\\Release.Autodesk.2025\\RevitMcpToolSet.dll"
  ],
  "pythonToolsetPaths": [
    "C:\\Users\\{user}\\source\\repos\\RevitDevTool\\samples\\PythonDemo\\mcp_toolset"
  ]
}
```

AutoCAD and Civil 3D use `%AppData%\RevitDevTool\{Version}\Settings\AcadMcpRegistryConfig.json`
(same root, separate file so it does not collide with Revit's):

```json
{
  "dotnetToolsetPaths": [],
  "pythonToolsetPaths": [
    "C:\\Users\\{user}\\source\\repos\\RevitDevTool\\samples\\PythonDemo\\mcp_acad_toolset"
  ]
}
```

Restart the host after editing either file; the registry is not hot-reloaded.

Register one of `PythonDemo/mcp_toolset` and `samples/RevitMcpToolSet` at a
time. Both expose the same `revit_*` names with different schemas (snake_case vs
camelCase arguments), so catalog resolve becomes ambiguous.

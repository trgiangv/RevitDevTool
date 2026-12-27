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

AutoCAD uses `%AppData%\RevitDevTool\{Version}\Settings\AcadMcpRegistryConfig.json`. Each vertical
has its own file beside it, such as `Civil3DMcpRegistryConfig.json` or `Plant3DMcpRegistryConfig.json`,
which starts as a copy of the AutoCAD one:

```json
{
  "dotnetToolsetPaths": [],
  "pythonToolsetPaths": [
    "C:\\Users\\{user}\\source\\repos\\RevitDevTool\\samples\\PythonDemo\\mcp_acad_toolset"
  ]
}
```

`add_tools` registers and reloads a toolset while the host runs, and writes the same file. Only an edit made
to the file by hand needs a host restart.

Register one of `PythonDemo/mcp_toolset` and `samples/RevitMcpToolSet` at a
time. Both expose the same `revit_*` names with different schemas (snake_case vs
camelCase arguments), so catalog resolve becomes ambiguous.

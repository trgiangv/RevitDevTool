using DevTools.Settings.Configs;

namespace AcadDevTool.Settings;

/// <summary>
/// AutoCAD-specific MCP registry config. Inherits all properties from McpRegistryConfig.
/// AutoCAD keeps it in AcadMcpRegistryConfig.json, apart from Revit's McpRegistryConfig.json. Each other product of the
/// family has its own file, such as Civil3DMcpRegistryConfig.json.
/// </summary>
public sealed class AcadMcpRegistryConfig : McpRegistryConfig;

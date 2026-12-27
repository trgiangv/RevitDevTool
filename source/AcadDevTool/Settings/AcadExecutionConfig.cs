using DevTools.Settings.Configs;

namespace AcadDevTool.Settings;

/// <summary>
/// AutoCAD-specific execution config. Inherits all properties from ExecutionConfig.
/// AutoCAD keeps it in AcadExecutionConfig.json, apart from Revit's ExecutionConfig.json. Each other product of the
/// family has its own file, such as Civil3DExecutionConfig.json.
/// </summary>
public sealed class AcadExecutionConfig : ExecutionConfig;

using DevTools.AssemblyIsolation;
using System.Reflection;

namespace RevitDevTool.Adapters;

internal class RevitHostAssemblies : HostAssemblies
{
    protected override IEnumerable<Assembly> LoadedByType
    {
        get
        {
            yield return typeof(Element).Assembly; // RevitAPI.dll
            yield return typeof(IExternalCommand).Assembly; // RevitAPIUI.dll
            yield return typeof(Autodesk.Windows.RibbonItem).Assembly; // Autodesk.Windows.dll
            yield return typeof(UIFramework.ApplicationTheme).Assembly; // UIFramework.dll
            yield return typeof(Autodesk.Windows.ToolBars.QuickAccessRedoButton).Assembly; // AdWindows.dll
            yield return typeof(UIFrameworkServices.QuickAccessToolBarService).Assembly; // UIFrameworkServices.dll
        }
    }

    protected override IReadOnlyList<string> LoadedByName { get; } =
    [
        "RevitAPIMacros",
        "RevitAPIIFC",
        "RevitAddinUtility",
        "RevitNET",
        "PackageContentParser"
    ];
}

internal sealed class AddinHostAssemblies : RevitHostAssemblies
{
    protected override IEnumerable<Assembly> LoadedByType =>
        base.LoadedByType.Append(typeof(DevTools.UI.Theme.ThemeManager).Assembly);
}

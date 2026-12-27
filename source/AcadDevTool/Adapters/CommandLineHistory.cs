using System.Runtime.CompilerServices;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;
using AcadUtils = Autodesk.AutoCAD.Internal.Utils;

namespace AcadDevTool.Adapters;

/// <summary>
/// The text that <c>Editor.WriteMessage</c> leaves on the command line, newest line first.
/// AutoCAD raises no event for it, so a run compares the history before and after.
/// </summary>
internal static class CommandLineHistory
{
    private const int MaxLines = 2048;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IReadOnlyList<string> Read()
    {
        if (AcadApp.DocumentManager.MdiActiveDocument is not { } document)
            return [];

        document.Editor.WriteMessage("\n");
        return AcadUtils.GetLastCommandLines(MaxLines, false);
    }

    public static string Added(IReadOnlyList<string> before, IReadOnlyList<string> after)
    {
        var count = 0;
        while (!after.Skip(count).SequenceEqual(before.Take(after.Count - count)))
            count++;

        return string.Join("\n", after.Take(count).Reverse()).Trim();
    }
}

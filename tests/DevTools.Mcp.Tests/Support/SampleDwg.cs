using ACadSharp;
using ACadSharp.IO;
using ACadSharp.Tables;
using System.IO;

namespace DevTools.Mcp.Tests.Support;

internal static class SampleDwg
{
    public static string Create(string folder)
    {
        var document = new CadDocument();
        document.Layers.Add(new Layer("Walls"));
        document.Layers.Add(new Layer("Doors") { IsOn = false });
        document.SummaryInfo.Title = "Sample";
        document.SummaryInfo.Author = "DevTools";

        var path = Path.Combine(folder, "sample.dwg");
        DwgWriter.Write(path, document);
        return path;
    }
}

using System.Xml;
using System.Xml.Linq;

namespace DevTools.Mcp.Acad.Plant;

/// <summary>What a Project.xml on disk says about its project, read without Plant 3D.</summary>
internal sealed record PlantProjectFile(string Path, string Version, bool IsCloud)
{
    private const string FileName = "Project.xml";
    private const string LocalServer = "Default";

    public static PlantProjectFile? Read(string path)
    {
        if (!System.IO.Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase))
            return null;

        try
        {
            var root = XDocument.Load(path).Root;
            if (root?.Element("ProjectParts") is null)
                return null;

            var server = (string?)root.Element("DocumentServer")?.Attribute("Name");
            return new PlantProjectFile(
                path,
                (string?)root.Element("ProjectVersion") ?? "0",
                !string.IsNullOrEmpty(server) && !server!.Equals(LocalServer, StringComparison.OrdinalIgnoreCase));
        }
        catch (XmlException)
        {
            return null;
        }
    }

    public static PlantProjectFile? OwnerOf(string drawingPath)
    {
        for (var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(drawingPath)); folder is not null; folder = System.IO.Path.GetDirectoryName(folder))
        {
            var file = System.IO.Path.Combine(folder, FileName);
            if (File.Exists(file) && Read(file) is { } project)
                return project;
        }

        return null;
    }
}

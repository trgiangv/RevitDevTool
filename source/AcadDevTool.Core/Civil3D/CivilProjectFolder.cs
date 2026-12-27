using System.Xml;
using System.Xml.Linq;

namespace AcadDevTool.Core.Civil3D;

/// <summary>A Civil 3D data shortcut project on disk, read without Civil 3D.</summary>
/// <param name="Path">The folder that holds <c>_Shortcuts</c>.</param>
/// <param name="Id">The id that an associated drawing stores.</param>
public sealed record CivilProjectFolder(string Path, string Id)
{
    public static CivilProjectFolder? Read(string folder)
    {
        var history = System.IO.Path.Combine(folder, "_Shortcuts", "ShortcutsHistory.xml");
        if (!File.Exists(history))
            return null;

        try
        {
            var id = (string?)XDocument.Load(history).Root?.Element("ShortProjectID")?.Attribute("uuid");
            return string.IsNullOrEmpty(id) ? null : new CivilProjectFolder(folder, id!);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    public static CivilProjectFolder? OwnerOf(string drawingPath)
    {
        for (var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(drawingPath)); folder is not null; folder = System.IO.Path.GetDirectoryName(folder))
        {
            if (Read(folder) is { } project)
                return project;
        }

        return null;
    }
}

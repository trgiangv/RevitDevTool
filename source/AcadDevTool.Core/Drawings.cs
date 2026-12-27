using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace AcadDevTool.Core;

/// <summary>Reads the drawings that are open in the host.</summary>
public static class Drawings
{
    public static Document? FindOpen(string filePath)
    {
        var path = Path.GetFullPath(filePath);
        return AcApp.DocumentManager.Cast<Document>()
            .FirstOrDefault(document => document.Name.Equals(path, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The saved paths of the xrefs that AutoCAD could not load, because the file is missing.</summary>
    public static IReadOnlyList<string> MissingXrefs(Database database)
    {
        using var transaction = database.TransactionManager.StartOpenCloseTransaction();
        var blocks = (BlockTable)transaction.GetObject(database.BlockTableId, OpenMode.ForRead);
        return blocks.Cast<ObjectId>()
            .Select(id => (BlockTableRecord)transaction.GetObject(id, OpenMode.ForRead))
            .Where(block => block is { IsFromExternalReference: true, XrefStatus: XrefStatus.FileNotFound or XrefStatus.Unresolved })
            .Select(block => block.PathName)
            .ToList();
    }
}

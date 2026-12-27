#if AUTOCAD2024_OR_GREATER
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DataShortcuts;
using System.Collections;
using CivilEntity = Autodesk.Civil.DatabaseServices.Entity;

namespace AcadDevTool.Core.Civil3D;

/// <summary>
/// The data shortcut project and references of an open drawing. It only reads: the working folder and
/// the current project belong to the user. Call it only in Civil 3D. Other hosts do not have its
/// assemblies, so no Civil type may appear in a signature or a field here.
/// </summary>
public static class CivilDrawing
{
    /// <summary>What a reader of the drawing must know about its project and references, or an empty text.</summary>
    public static string Describe(Database database, string drawingPath)
    {
        var parts = new List<string>();
        var references = References(database);
        var id = DataShortcuts.GetAssociateShortcutProjectIdFromDrawing(database);

        // GetDSProjectId is not used to find the project: it changes the working folder of the user.
        if (CurrentProject() is { } current && current.Id == id)
            parts.Add($"Its data shortcut project is '{current.Path}'.");
        else if (!string.IsNullOrEmpty(id))
            parts.Add($"Its data shortcut project '{id}' is not the current one. The user sets it in Toolspace.");
        else if (CivilProjectFolder.OwnerOf(drawingPath) is { } owner)
            parts.Add($"It is in the folder of the data shortcut project '{owner.Path}', but is not associated with it.");

        AddList(parts, "Data references with no source, which show old data", references.Where(reference => !reference.SourceExists));
        AddList(parts, "Data references that are out of date until the user synchronizes them", references.Where(reference => reference is { SourceExists: true, IsStale: true }));
        return string.Join(" ", parts);
    }

    private static List<CivilReference> References(Database database)
    {
        var document = CivilDocument.GetCivilDocument(database);
        var references = new List<CivilReference>();
        using var transaction = database.TransactionManager.StartOpenCloseTransaction();

        foreach (ObjectId id in document.GetAlignmentIds())
        {
            var alignment = (Alignment)transaction.GetObject(id, OpenMode.ForRead);
            Add(id);
            AddAll(alignment.GetProfileIds());
            AddAll(alignment.GetSampleLineGroupIds());
        }

        AddAll(document.GetSurfaceIds());
        AddAll(document.GetPipeNetworkIds());
        AddAll(document.GetViewFrameGroupIds());
        AddAll(document.CorridorCollection);
        AddAll(document.GetPressurePipeNetworkIds());
        return references;

        void AddAll(IEnumerable ids)
        {
            foreach (ObjectId id in ids)
                Add(id);
        }

        void Add(ObjectId id)
        {
            if (transaction.GetObject(id, OpenMode.ForRead) is not CivilEntity { IsReferenceObject: true } entity)
                return;

            var source = entity.GetReferenceInfo();
            references.Add(new CivilReference(
                entity.GetType().Name,
                entity.Name,
                source.SourceDrawing,
                source.IsSourceDrawingExistent && entity.IsReferencedSourceExisting,
                entity.IsReferenceStale));
        }
    }

    private static CivilProjectFolder? CurrentProject()
    {
        var name = DataShortcuts.GetCurrentProjectFolder();
        return string.IsNullOrEmpty(name) ? null : CivilProjectFolder.Read(Path.Combine(DataShortcuts.GetWorkingFolder(), name));
    }

    private static void AddList(List<string> parts, string title, IEnumerable<CivilReference> references)
    {
        var names = references.Select(reference => reference.ToString()).ToList();
        if (names.Count > 0)
            parts.Add($"{title}: {string.Join(", ", names)}.");
    }
}
#endif

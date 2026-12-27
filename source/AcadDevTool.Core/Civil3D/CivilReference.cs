namespace AcadDevTool.Core.Civil3D;

/// <summary>An object that a drawing takes from another drawing through a data shortcut.</summary>
public sealed record CivilReference(string Type, string Name, string Source, bool SourceExists, bool IsStale)
{
    public override string ToString() => $"{Type} '{Name}' from '{Source}'";
}

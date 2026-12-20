using System.Text;
using System.Xml.Linq;

namespace DevTools.FileMetadata.Revit;

internal static class TransmissionDataReader
{
    private const string StreamName = "TransmissionData";

    public static TransmissionData? Read(RevitCompoundFile file)
    {
        using var ms = file.TryReadStream(StreamName);
        if (ms is null) return null;

        using var reader = new BinaryReader(ms, Encoding.Unicode);
        var length = reader.ReadInt32();
        var xml = new string(reader.ReadChars(length));

        return Parse(XDocument.Parse(xml).Root);
    }

    private static TransmissionData? Parse(XElement? root) =>
        root is null
            ? null
            : new TransmissionData
            {
                IsTransmitted = (bool?)root.Attribute("isTransmitted") ?? false,
                UserData = (string?)root.Attribute("userData"),
                Version = (int?)root.Attribute("version") ?? 0,
                ExternalFileReferences = root.Elements("ExternalFileReference").Select(ParseReference).ToList()
            };

    private static ExternalFileReference ParseReference(XElement element) => new()
    {
        ElementId = (int?)element.Element(nameof(ExternalFileReference.ElementId)) ?? 0,
        ExternalFileReferenceType = (string?)element.Element(nameof(ExternalFileReference.ExternalFileReferenceType)),
        LastSavedPath = (string?)element.Element(nameof(ExternalFileReference.LastSavedPath)),
        LastSavedAbsolutePath = (string?)element.Element(nameof(ExternalFileReference.LastSavedAbsolutePath)),
        LastSavedCentralServerLocation = (string?)element.Element(nameof(ExternalFileReference.LastSavedCentralServerLocation)),
        LastSavedPathType = (string?)element.Element(nameof(ExternalFileReference.LastSavedPathType)),
        LastSavedLoadState = (string?)element.Element(nameof(ExternalFileReference.LastSavedLoadState)),
        DesiredPath = (string?)element.Element(nameof(ExternalFileReference.DesiredPath)),
        DesiredCentralServerLocation = (string?)element.Element(nameof(ExternalFileReference.DesiredCentralServerLocation)),
        DesiredPathType = (string?)element.Element(nameof(ExternalFileReference.DesiredPathType)),
        DesiredLoadState = (string?)element.Element(nameof(ExternalFileReference.DesiredLoadState))
    };
}

public sealed record TransmissionData
{
    public bool IsTransmitted { get; set; }

    public string? UserData { get; set; }

    public int Version { get; set; }

    public List<ExternalFileReference> ExternalFileReferences { get; set; } = [];
}

[PublicAPI]
public sealed record ExternalFileReference
{
    public int ElementId { get; set; }
    public string? ExternalFileReferenceType { get; set; }
    public string? LastSavedPath { get; set; }
    public string? LastSavedAbsolutePath { get; set; }
    public string? LastSavedCentralServerLocation { get; set; }
    public string? LastSavedPathType { get; set; }
    public string? LastSavedLoadState { get; set; }
    public string? DesiredPath { get; set; }
    public string? DesiredCentralServerLocation { get; set; }
    public string? DesiredPathType { get; set; }
    public string? DesiredLoadState { get; set; }
}

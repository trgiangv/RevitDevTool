using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

/// <summary>
/// Metadata references of a compiled assembly to API that Microsoft.Testing.Platform 3.0
/// removed. A testing runtime binds to the user's MTP, so one such reference is a
/// TypeLoadException or MissingMethodException in the user's host.
/// </summary>
internal static class RemovedPlatformApis
{
    private const string Platform = "Microsoft.Testing.Platform";

    private static readonly string[] Types =
    [
        "Microsoft.Testing.Platform.Extensions.Messages.CancelledTestNodeStateProperty",
        "Microsoft.Testing.Platform.Helpers.AppVersion",
    ];

    private static readonly string[] Members =
    [
        "CreateServerModeBuilderAsync",
        "get_HasExitedGracefully",
        "AddTestSessionLifetimeHandle",
    ];

    public static IReadOnlyList<string> ReferencedBy(string assemblyPath)
    {
        using var stream = File.OpenRead(assemblyPath);
        using var image = new PEReader(stream);
        var reader = image.GetMetadataReader();
        var found = new List<string>();

        foreach (var handle in reader.TypeReferences)
        {
            var type = reader.GetTypeReference(handle);
            var name = FullName(reader, type);
            if (Types.Contains(name) || IsPlatformPolyfill(reader, type))
                found.Add(name);
        }

        foreach (var handle in reader.MemberReferences)
        {
            var member = reader.GetMemberReference(handle);
            var name = reader.GetString(member.Name);
            if (member.Parent.Kind == HandleKind.TypeReference
                && Members.Contains(name)
                && FullName(reader, reader.GetTypeReference((TypeReferenceHandle)member.Parent))
                    .StartsWith(Platform, StringComparison.Ordinal))
            {
                found.Add(name);
            }
        }

        return found;
    }

    private static bool IsPlatformPolyfill(MetadataReader reader, TypeReference type) =>
        type.ResolutionScope.Kind == HandleKind.AssemblyReference
        && reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope).Name) == Platform
        && !reader.GetString(type.Namespace).StartsWith("Microsoft.", StringComparison.Ordinal);

    private static string FullName(MetadataReader reader, TypeReference type) =>
        reader.GetString(type.Namespace) + "." + reader.GetString(type.Name);
}

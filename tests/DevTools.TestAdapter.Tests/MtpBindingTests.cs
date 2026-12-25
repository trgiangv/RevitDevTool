using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace DevTools.TestAdapter.Tests;

[TestClass]
public sealed class MtpBindingTests
{
    private const string Platform = "Microsoft.Testing.Platform";
    private const byte RequiredModifier = 0x1f;

    /// <summary>
    /// An init setter's signature names the IsExternalInit of the platform build it was compiled
    /// against. A net8 test project on MTP 3 runs another build, so such a call does not bind.
    /// </summary>
    [TestMethod]
    public void Adapter_calls_no_init_setter_of_the_platform()
    {
        using var stream = File.OpenRead(typeof(TestNodeProperties).Assembly.Location);
        using var image = new PEReader(stream);
        var reader = image.GetMetadataReader();

        var calls = reader.MemberReferences
            .Select(reader.GetMemberReference)
            .Where(member => member.GetKind() == MemberReferenceKind.Method
                && IsPlatformType(reader, member.Parent)
                && ReturnsModifiedVoid(reader, member))
            .Select(member => reader.GetString(member.Name))
            .ToArray();

        Assert.IsEmpty(calls, string.Join(", ", calls));
    }

    private static bool IsPlatformType(MetadataReader reader, EntityHandle parent)
    {
        if (parent.Kind != HandleKind.TypeReference)
            return false;

        var scope = reader.GetTypeReference((TypeReferenceHandle)parent).ResolutionScope;
        return scope.Kind == HandleKind.AssemblyReference
            && reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name) == Platform;
    }

    private static bool ReturnsModifiedVoid(MetadataReader reader, MemberReference member)
    {
        var signature = reader.GetBlobReader(member.Signature);
        if (signature.ReadSignatureHeader().IsGeneric)
            signature.ReadCompressedInteger();
        signature.ReadCompressedInteger();
        return signature.ReadByte() == RequiredModifier;
    }
}

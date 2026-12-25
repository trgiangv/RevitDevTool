using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Build.Tools;

/// <summary>
///     Finds calls to init setters that throw <see cref="MissingMethodException"/> at run time although the build passed.
///     The signature of an init setter names its <c>IsExternalInit</c>: the one of .NET in a net8 or net10 build, a private
///     copy in a netstandard2.0 build. A caller compiled against one build does not bind to the other. NuGet makes that
///     switch without a word when a package drops a target framework.
/// </summary>
public static class InitSetterBinding
{
    private const string Runtime = "runtime";
    private const byte RequiredModifier = 0x1f;

    /// <summary>One line per broken call, for the DLLs that load together from <paramref name="folder"/>.</summary>
    public static IReadOnlyList<string> Broken(string folder)
    {
        var opened = Directory.EnumerateFiles(folder, "*.dll")
            .Select(Module.TryOpen)
            .OfType<Module>()
            .ToArray();
        var modules = opened
            .GroupBy(module => module.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.OrderByDescending(module => module.Name.Equals(module.FileName, StringComparison.OrdinalIgnoreCase)).First(),
                StringComparer.OrdinalIgnoreCase);
        try
        {
            return modules.Values.SelectMany(module => BrokenCalls(module, modules)).Distinct().Order(StringComparer.Ordinal).ToArray();
        }
        finally
        {
            foreach (var module in opened) module.Dispose();
        }
    }

    private static IEnumerable<string> BrokenCalls(Module caller, Dictionary<string, Module> modules)
    {
        foreach (var handle in caller.Reader.MemberReferences)
        {
            var call = caller.Reader.GetMemberReference(handle);
            if (call.GetKind() != MemberReferenceKind.Method
                || caller.ReturnModifier(call.Signature, modules) is not { } expected
                || caller.Declaring(call.Parent) is not { } declaring
                || !modules.TryGetValue(declaring.Assembly, out var target))
                continue;

            var name = caller.Reader.GetString(call.Name);
            if (target.ReturnModifiers(declaring.Type, name, modules) is { Length: > 0 } actual && !actual.Contains(expected))
                yield return $"{caller.Name} calls {declaring.Type}.{name} with IsExternalInit of {expected}, but {target.Name} has it with {string.Join(", ", actual)}";
        }
    }

    private sealed class Module(string path, PEReader image, MetadataReader reader) : IDisposable
    {
        private readonly Lazy<ILookup<string, TypeDefinitionHandle>> _types =
            new(() => reader.TypeDefinitions.ToLookup(handle => DefinitionName(reader, handle), StringComparer.Ordinal));

        public MetadataReader Reader => reader;

        public string Name { get; } = reader.GetString(reader.GetAssemblyDefinition().Name);

        public string FileName { get; } = Path.GetFileNameWithoutExtension(path);

        public static Module? TryOpen(string path)
        {
            var image = new PEReader(File.OpenRead(path));
            try
            {
                if (image.HasMetadata && image.GetMetadataReader() is { IsAssembly: true } reader)
                    return new Module(path, image, reader);
            }
            catch (BadImageFormatException)
            {
                // Not a managed DLL.
            }

            image.Dispose();
            return null;
        }

        public void Dispose() => image.Dispose();

        /// <summary>The assembly and full name of the type a member belongs to; a generic instance gives its definition.</summary>
        public (string Assembly, string Type)? Declaring(EntityHandle parent)
        {
            if (parent.Kind == HandleKind.TypeSpecification)
            {
                var signature = reader.GetBlobReader(reader.GetTypeSpecification((TypeSpecificationHandle)parent).Signature);
                if (signature.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance)
                    return null;

                signature.ReadByte();
                parent = signature.ReadTypeHandle();
            }

            return parent.Kind switch
            {
                HandleKind.TypeDefinition => (Name, DefinitionName(reader, (TypeDefinitionHandle)parent)),
                HandleKind.TypeReference => Reference((TypeReferenceHandle)parent),
                _ => null
            };
        }

        /// <summary>The owner of the required modifier on the return type, or null when the method has none.</summary>
        public string? ReturnModifier(BlobHandle methodSignature, Dictionary<string, Module> modules)
        {
            var signature = reader.GetBlobReader(methodSignature);
            if (signature.ReadSignatureHeader().IsGeneric)
                signature.ReadCompressedInteger();
            signature.ReadCompressedInteger();
            if (signature.ReadByte() != RequiredModifier || Declaring(signature.ReadTypeHandle()) is not { } modifier)
                return null;

            // A build for .NET 5 or later has no copy of its own: it uses the type of .NET, and some forward to it.
            if (!modules.TryGetValue(modifier.Assembly, out var owner) || owner.Forwards(modifier.Type))
                return Runtime;

            // ILRepack keeps more than one copy in a merged assembly, each under its own name.
            return modifier.Type.EndsWith(".IsExternalInit", StringComparison.Ordinal) ? owner.Name : $"{owner.Name} ({modifier.Type})";
        }

        public string[] ReturnModifiers(string type, string method, Dictionary<string, Module> modules) =>
            _types.Value[type]
                .SelectMany(handle => reader.GetTypeDefinition(handle).GetMethods())
                .Select(reader.GetMethodDefinition)
                .Where(definition => reader.StringComparer.Equals(definition.Name, method))
                .Select(definition => ReturnModifier(definition.Signature, modules) ?? "none")
                .Distinct()
                .ToArray();

        private bool Forwards(string type) =>
            reader.ExportedTypes.Select(reader.GetExportedType)
                .Any(exported => exported.IsForwarder && FullName(reader, exported.Namespace, exported.Name) == type);

        private (string Assembly, string Type)? Reference(TypeReferenceHandle handle)
        {
            var type = reader.GetTypeReference(handle);
            var name = FullName(reader, type.Namespace, type.Name);
            return type.ResolutionScope.Kind switch
            {
                HandleKind.AssemblyReference =>
                    (reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope).Name), name),
                HandleKind.TypeReference when Reference((TypeReferenceHandle)type.ResolutionScope) is { } outer =>
                    (outer.Assembly, $"{outer.Type}+{name}"),
                HandleKind.ModuleDefinition => (Name, name),
                _ => null
            };
        }

        private static string DefinitionName(MetadataReader reader, TypeDefinitionHandle handle)
        {
            var type = reader.GetTypeDefinition(handle);
            var name = FullName(reader, type.Namespace, type.Name);
            var outer = type.GetDeclaringType();
            return outer.IsNil ? name : $"{DefinitionName(reader, outer)}+{name}";
        }

        private static string FullName(MetadataReader reader, StringHandle space, StringHandle name) =>
            space.IsNil ? reader.GetString(name) : $"{reader.GetString(space)}.{reader.GetString(name)}";
    }
}

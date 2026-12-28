using Mono.Cecil;
using Mono.Cecil.Cil;

namespace DevTools.BindingFixer;

/// <summary>
///     Repairs calls to init setters that would throw <see cref="MissingMethodException"/>. The signature of an init setter
///     names its <c>IsExternalInit</c>: the one of .NET in a net8 build, a private copy in a netstandard2.0 build. A caller
///     compiled against one build does not bind to the other, so the call is pointed at the type that the shipped DLL names.
///     Only calls that cannot bind are changed; a DLL without one keeps its bytes.
/// </summary>
public static class InitSetterFixer
{
    private const string InitType = "IsExternalInit";
    private const string Runtime = "";

    private static readonly AssemblyNameReference SystemRuntime = new("System.Runtime", new Version(8, 0, 0, 0))
    {
        PublicKeyToken = [0xb0, 0x3f, 0x5f, 0x7f, 0x11, 0xd5, 0x0a, 0x3a]
    };

    /// <summary>
    ///     The changed DLLs with the number of repaired references. Cecil reads <paramref name="references"/>, the
    ///     reference paths of the compile, when a changed DLL names a type that is not in <paramref name="folder"/>.
    /// </summary>
    public static IReadOnlyList<(string File, int Calls)> Fix(string folder, IEnumerable<string> references)
    {
        using var resolver = new ReferenceResolver(folder, references);
        using var shipped = new ShippedModules(folder, resolver);
        var changed = new List<(string, int)>();
        foreach (var (path, module) in shipped.Loaded)
        {
            if (!shipped.HasBrokenCall(module)) continue;

            using var writable = TryRead(path, resolver, symbols: true)!;
            var calls = shipped.Repair(writable);
            Replace(path, writable);
            changed.Add((Path.GetFileName(path), calls));
        }

        return changed;
    }
    private static TypeReference? InitModifier(TypeReference? type) =>
        type is RequiredModifierType { ModifierType: var modifier } && modifier.Name.EndsWith(InitType, StringComparison.Ordinal) ? modifier : null;

    // Cecil gives a call on a generic type its own object per call site, so the bodies are the only complete source.
    private static MethodReference[] Calls(ModuleDefinition module) =>
        module.GetTypes()
            .SelectMany(type => type.Methods)
            .Where(method => method.HasBody)
            .SelectMany(method => method.Body.Instructions)
            .Select(instruction => instruction.Operand)
            .OfType<MethodReference>()
            .Select(call => call is GenericInstanceMethod generic ? generic.ElementMethod : call)
            .Where(call => call is not MethodDefinition)
            .Distinct()
            .ToArray();

    private static ModuleDefinition? TryRead(string path, IAssemblyResolver resolver, bool symbols)
    {
        var parameters = new ReaderParameters { AssemblyResolver = resolver, InMemory = true };
        if (symbols)
        {
            parameters.ReadSymbols = true;
            // A Release merge writes no symbols and leaves the PDB of before the merge.
            parameters.ThrowIfSymbolsAreNotMatching = false;
            parameters.SymbolReaderProvider = new DefaultSymbolReaderProvider(throwIfNoSymbol: false);
        }

        try
        {
            return ModuleDefinition.ReadModule(path, parameters);
        }
        catch (BadImageFormatException)
        {
            return null;
        }
    }

    // Through a new file: the output can be a hard link into the NuGet cache.
    private static void Replace(string path, ModuleDefinition module)
    {
        var staging = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(path)!, $".binding-{Environment.ProcessId}"));
        try
        {
            module.Write(Path.Combine(staging.FullName, Path.GetFileName(path)), new WriterParameters { WriteSymbols = module.HasSymbols });
            foreach (var file in staging.GetFiles())
                file.MoveTo(Path.Combine(Path.GetDirectoryName(path)!, file.Name), overwrite: true);
        }
        finally
        {
            staging.Delete(recursive: true);
        }
    }

    /// <summary>The DLLs of the folder that .NET loads: of two files with one assembly name, the file that has that name.</summary>
    private sealed class ShippedModules : IDisposable
    {
        private readonly (string Path, ModuleDefinition Module)[] _read;
        private readonly Dictionary<string, (string Path, ModuleDefinition Module)> _byName;

        public ShippedModules(string folder, IAssemblyResolver resolver)
        {
            _read = Directory.EnumerateFiles(folder, "*.dll")
                .Select(path => (Path: path, Module: TryRead(path, resolver, symbols: false)))
                .Where(item => item.Module?.Assembly != null)
                .Select(item => (item.Path, Module: item.Module!))
                .ToArray();
            _byName = _read
                .GroupBy(item => item.Module.Assembly.Name.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.OrderByDescending(HasAssemblyFileName).First(), StringComparer.OrdinalIgnoreCase);
        }

        public IEnumerable<(string Path, ModuleDefinition Module)> Loaded => _byName.Values;

        public bool HasBrokenCall(ModuleDefinition module) =>
            module.GetMemberReferences().OfType<MethodReference>().Any(call => Mismatch(call, module) != null);

        public int Repair(ModuleDefinition module)
        {
            var calls = 0;
            foreach (var call in Calls(module))
            {
                if (Mismatch(call, module) is not { } setter) continue;

                call.ReturnType = new RequiredModifierType(Import(setter, module), ((RequiredModifierType)call.ReturnType).ElementType);
                calls++;
            }

            return calls;
        }

        public void Dispose()
        {
            foreach (var (_, module) in _read) module.Dispose();
        }

        private static bool HasAssemblyFileName((string Path, ModuleDefinition Module) item) =>
            item.Module.Assembly.Name.Name.Equals(Path.GetFileNameWithoutExtension(item.Path), StringComparison.OrdinalIgnoreCase);

        // The modifier the shipped setter has, when the call names another one.
        private TypeReference? Mismatch(MethodReference call, ModuleDefinition caller)
        {
            if (InitModifier(call.ReturnType) is not { } named) return null;

            var type = call.DeclaringType.GetElementType();
            // After a merge the caller and the setter are in one DLL.
            if (!_byName.TryGetValue(AssemblyOf(type, caller), out var target)) return null;

            var setter = target.Module.GetType(type.FullName)?.Methods.FirstOrDefault(method => method.Name == call.Name);
            return InitModifier(setter?.ReturnType) is { } shipped && Owner(shipped, target.Module) != Owner(named, caller) ? shipped : null;
        }

        // A build for .NET 5 or later has no copy of its own: it uses the type of .NET, and some forward to it.
        // Without the type or a forward the name leads nowhere, so it keeps the assembly and matches no setter.
        private (string Assembly, string Type) Owner(TypeReference modifier, ModuleDefinition module) =>
            _byName.TryGetValue(AssemblyOf(modifier, module), out var owner)
            && !owner.Module.ExportedTypes.Any(type => type.IsForwarder && type.FullName == modifier.FullName)
                ? (owner.Module.Assembly.Name.Name, modifier.FullName)
                : (Runtime, InitType);

        private TypeReference Import(TypeReference shipped, ModuleDefinition caller)
        {
            var (assembly, _) = Owner(shipped, shipped.Module);
            if (assembly == caller.Assembly.Name.Name) return caller.GetType(shipped.FullName);

            var name = assembly == Runtime ? SystemRuntime : _byName[assembly].Module.Assembly.Name;
            var scope = caller.AssemblyReferences.FirstOrDefault(reference => reference.Name == name.Name);
            if (scope == null)
            {
                scope = new AssemblyNameReference(name.Name, name.Version) { PublicKeyToken = name.PublicKeyToken };
                caller.AssemblyReferences.Add(scope);
            }

            return new TypeReference(shipped.Namespace, shipped.Name, caller, scope);
        }

        private static string AssemblyOf(TypeReference type, ModuleDefinition module) =>
            type.Scope is AssemblyNameReference reference ? reference.Name : module.Assembly.Name.Name;
    }
    private sealed class ReferenceResolver : DefaultAssemblyResolver
    {
        private readonly string _folder;
        private readonly Dictionary<string, string> _references;

        public ReferenceResolver(string folder, IEnumerable<string> references)
        {
            _folder = folder;
            _references = references.Where(File.Exists)
                .GroupBy(path => Path.GetFileNameWithoutExtension(path), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            AddSearchDirectory(folder);
        }

        // Before the runtime of this tool: its WindowsBase is a facade without the WPF types.
        public override AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters) =>
            !File.Exists(Path.Combine(_folder, name.Name + ".dll")) && _references.TryGetValue(name.Name, out var path)
                ? AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = this, InMemory = true })
                : base.Resolve(name, parameters);
    }
}

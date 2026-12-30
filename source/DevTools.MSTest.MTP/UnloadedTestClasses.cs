using DevTools.Testing.Abstractions;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace DevTools.MSTest.MTP;

/// <summary>
/// MSTest leaves out a test class that does not load, without a word. The metadata of the test
/// assembly still names it.
/// </summary>
internal static class UnloadedTestClasses
{
    private const string TestClass = "TestClassAttribute";

    public static void ThrowIfAny(Assembly testAssembly, IEnumerable<Type> loaded)
    {
        var names = new HashSet<string>(loaded.Select(type => type.FullName!), StringComparer.Ordinal);
        var missing = NamesIn(testAssembly.Location).Where(name => !names.Contains(name)).ToList();
        if (missing.Count == 0)
            return;

        throw new TestingDiscoveryFailedException(
            "MSTest cannot list these test classes outside the host: "
            + string.Join("; ", missing.Select(name => $"{name} needs {WantedBy(testAssembly, name)}"))
            + ". Keep host types out of their base lists and fields.");
    }

    private static List<string> NamesIn(string assemblyPath)
    {
        using var file = File.OpenRead(assemblyPath);
        using var image = new PEReader(file);
        var reader = image.GetMetadataReader();
        return reader.TypeDefinitions
            .Where(type => reader.GetTypeDefinition(type).GetCustomAttributes().Any(attribute => IsTestClass(reader, attribute)))
            .Select(type => FullName(reader, type))
            .ToList();
    }

    private static bool IsTestClass(MetadataReader reader, CustomAttributeHandle attribute)
    {
        var constructor = reader.GetCustomAttribute(attribute).Constructor;
        return IsTestClass(reader, constructor.Kind == HandleKind.MethodDefinition
            ? reader.GetMethodDefinition((MethodDefinitionHandle)constructor).GetDeclaringType()
            : reader.GetMemberReference((MemberReferenceHandle)constructor).Parent);
    }

    private static bool IsTestClass(MetadataReader reader, EntityHandle type)
    {
        return type.Kind switch
        {
            HandleKind.TypeReference => reader.GetString(reader.GetTypeReference((TypeReferenceHandle)type).Name)
                .EndsWith(TestClass, StringComparison.Ordinal),
            HandleKind.TypeDefinition => reader.GetTypeDefinition((TypeDefinitionHandle)type).BaseType is { IsNil: false } parent
                && IsTestClass(reader, parent),
            _ => false
        };
    }

    private static string FullName(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var type = reader.GetTypeDefinition(handle);
        var name = reader.GetString(type.Name);
        if (type.GetDeclaringType() is { IsNil: false } outer)
            return FullName(reader, outer) + "+" + name;

        var space = reader.GetString(type.Namespace);
        return space.Length == 0 ? name : space + "." + name;
    }

    private static string WantedBy(Assembly testAssembly, string className)
    {
        try
        {
            testAssembly.GetType(className, throwOnError: true);
            return "a type that does not load";
        }
        catch (FileNotFoundException exception) when (exception.FileName is { Length: > 0 } file)
        {
            return DllOf(file);
        }
        catch (FileLoadException exception) when (exception.FileName is { Length: > 0 } file)
        {
            return DllOf(file);
        }
        catch (TypeLoadException exception)
        {
            return exception.TypeName;
        }
    }

    private static string DllOf(string assemblyName) => assemblyName.Split(',')[0] + ".dll";
}

using System.Reflection;

namespace DevTools.AssemblyIsolation.Metadata;

public sealed class MetadataScan
{
    private readonly List<string> _skipped = [];

    public IReadOnlyList<string> Skipped => _skipped;

    public IReadOnlyList<Type> GetTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            foreach (var loaderException in ex.LoaderExceptions.OfType<Exception>())
                _skipped.Add($"{assembly.GetName().Name}: {loaderException.Message}");
            return ex.Types.OfType<Type>().ToArray();
        }
    }

    /// <summary>
    /// The methods of the type. When its base type cannot be resolved, such as one that the host loads
    /// from bytes, only the methods that the type declares itself.
    /// </summary>
    public IReadOnlyList<MethodInfo> GetMethods(Type type, BindingFlags flags)
    {
        try
        {
            return type.GetMethods(flags);
        }
        catch (Exception ex) when (IsUnresolvedReference(ex))
        {
            return TryRead(type.FullName!, () => type.GetMethods(flags | BindingFlags.DeclaredOnly), out var declared) ? declared : [];
        }
    }

    /// <summary>
    /// Whether the type implements the interface. When its base type cannot be resolved, the answer is
    /// unknown: it counts as a skip only if the type has the attribute that such a type must carry.
    /// </summary>
    public bool Implements(Type type, string interfaceFullName, string attributeFullName)
    {
        try
        {
            return type.GetInterfaces().Any(contract => contract.FullName == interfaceFullName);
        }
        catch (Exception ex) when (IsUnresolvedReference(ex))
        {
            if (FindAttribute(type, attributeFullName) is not null)
                _skipped.Add($"{type.FullName}: {ex.Message}");
            return false;
        }
    }

    public bool TryRead<T>(string member, Func<T> read, out T value)
    {
        try
        {
            value = read();
            return true;
        }
        catch (Exception ex) when (IsUnresolvedReference(ex))
        {
            _skipped.Add($"{member}: {ex.Message}");
            value = default!;
            return false;
        }
    }

    public static CustomAttributeData? FindAttribute(MemberInfo member, string attributeFullName)
    {
        foreach (var data in member.GetCustomAttributesData())
        {
            try
            {
                if (data.AttributeType.FullName == attributeFullName)
                    return data;
            }
            catch (Exception ex) when (IsUnresolvedReference(ex))
            {
            }
        }

        return null;
    }

    private static bool IsUnresolvedReference(Exception ex) =>
        ex is FileNotFoundException or FileLoadException or TypeLoadException;
}

using System.IO;
using System.Reflection;

namespace DevTools.Execution.Providers;

/// <summary>
/// FSI compile refs are the on-disk locations of parent bindings.
/// Non-virtual so session ⊆ parent cannot be overridden per host.
/// </summary>
internal static class CompiledScriptBridgeExtensions
{
    public static IEnumerable<string> GetSessionReferences(this ICompiledScriptBridge bridge) =>
        bridge.GetParentBindings().FilePaths();

    public static IEnumerable<string> FilePaths(this IEnumerable<Assembly> assemblies) =>
        assemblies.Where(assembly => !assembly.IsDynamic)
            .Select(assembly => assembly.Location)
            .Where(File.Exists);
}

using DevTools.Testing.Abstractions;
using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Loading;
using Microsoft.VisualStudio.TestPlatform.MSTestAdapter.PlatformServices.SourceGeneration;
using System.Reflection;

namespace DevTools.MSTest.MTP;

[UsedImplicitly]
public sealed class MSTestTestDiscoverer : ITestDiscoverer
{
    private static readonly HashSet<Assembly> Registered = [];

    /// <summary>
    /// A filtered discovery returns the selected tests plus the tests they <c>[DependsOn]</c>
    /// (transitively): MSTest only orders prerequisites that are part of the run, so the set
    /// the testhost publishes and sends to the host has to contain them.
    /// </summary>
    public IReadOnlyList<TestDiscoveredTest> Discover(string assemblyPath, TestSelection selection)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assemblyPath);
        ArgumentNullException.ThrowIfNull(selection);
        if (selection.Kind == TestSelectionKind.FrameworkFilter || selection is { Kind: TestSelectionKind.TestIds, TestIds.Count: 0 })
            return [];

        var fullPath = Path.GetFullPath(assemblyPath);
        if (!File.Exists(fullPath))
            throw new TestingDiscoveryFailedException("MSTest test assembly not found: " + fullPath);

        using var load = DiscoveryAssemblyLoad.Open(fullPath);
        var testAssembly = load.Assembly;
        Register(testAssembly);
        var listed = MSTestCatalog.Discover(testAssembly);
        var selected = Select(listed, selection);
        return selection.Kind == TestSelectionKind.All
            ? selected
            : WithPrerequisites(testAssembly, listed, selected);
    }

    /// <summary>
    /// MSTest reads every type of an assembly and fails when one does not load. Registered types
    /// replace that read. An empty list keeps it, and only ties the metadata to this copy.
    /// MSTest adds up what is registered, so an assembly is registered once.
    /// </summary>
    private static void Register(Assembly testAssembly)
    {
        var types = MSTestExpansion.LoadableTypes(testAssembly, out var isComplete);
        if (!isComplete)
            UnloadedTestClasses.ThrowIfAny(testAssembly, types);
        if (isComplete && !HasAnotherCopy(testAssembly))
            return;

        lock (Registered)
        {
            if (!Registered.Add(testAssembly))
                return;
        }

        ReflectionMetadataHook.Register(
            testAssembly,
            isComplete ? Type.EmptyTypes : types,
            new Dictionary<Type, MethodInfo[]>());
    }

    private static bool HasAnotherCopy(Assembly testAssembly)
    {
        var name = testAssembly.GetName().Name;
        return AppDomain.CurrentDomain.GetAssemblies().Any(loaded =>
            !loaded.IsDynamic
            && !ReferenceEquals(loaded, testAssembly)
            && string.Equals(loaded.GetName().Name, name, StringComparison.OrdinalIgnoreCase));
    }
    private static List<TestDiscoveredTest> WithPrerequisites(
        Assembly testAssembly,
        IReadOnlyList<TestDiscoveredTest> listed,
        List<TestDiscoveredTest> selected)
    {
        if (selected.Count == 0)
            return selected;

        var byId = new Dictionary<string, TestDiscoveredTest>(StringComparer.Ordinal);
        foreach (var test in listed)
            byId.TryAdd(test.TestId, test);

        return MSTestExpansion.Expand(testAssembly, listed, selected.Select(test => test.TestId))
            .Where(byId.ContainsKey)
            .Select(id => byId[id])
            .ToList();
    }

    private static List<TestDiscoveredTest> Select(
        IReadOnlyList<TestDiscoveredTest> listed,
        TestSelection selection)
    {
        var matcher = TestSelectionMatcher.For(selection);
        return listed.Where(test => matcher.Matches(test)).ToList();
    }
}

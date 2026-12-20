using DevTools.Tests.Architecture;

namespace DevTools.Daemon.Tests.Architecture;

[TestClass]
public sealed class StructureTests
{
    private static readonly Lazy<KnownList> Known = new(() => new KnownList(RepoRoot.KnownList("structure.known.txt")));

    [TestMethod]
    public void NamespacesMatchFolders() =>
        Check(StructureScan.NamespaceMismatches(RepoRoot.Path, RepoRoot.Projects), "namespace: ", "namespace mismatch");

    [TestMethod]
    public void TypeNamesStayUnique() =>
        Check(StructureScan.DuplicateTypeNames(RepoRoot.Path, RepoRoot.Projects), "duplicate: ", "duplicate type name");

    [TestMethod]
    public void StaticClassesListed() =>
        Check(StructureScan.StaticClasses(RepoRoot.Path, RepoRoot.Projects), "static: ", "static class",
            "put the code in the type that owns the concept, or ask the owner for a line with a reason");

    private static void Check(IEnumerable<string> found, string prefix, string noun, string? advice = null)
    {
        var message = advice is null
            ? Known.Value.Check(found, line => line.StartsWith(prefix, StringComparison.Ordinal), noun)
            : Known.Value.Check(found, line => line.StartsWith(prefix, StringComparison.Ordinal), noun, advice);
        Assert.AreEqual(string.Empty, message);
    }
}

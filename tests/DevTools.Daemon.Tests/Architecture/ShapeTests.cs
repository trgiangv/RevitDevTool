using DevTools.Tests.Architecture;

namespace DevTools.Daemon.Tests.Architecture;

[TestClass]
public sealed class ShapeTests
{
    private const int TypeLines = 200;
    private const int MethodLines = 40;
    private const int Complexity = 9;
    private const int CtorParams = 5;
    private const int CodeBehindLines = 40;
    private const int FolderFiles = 20;

    private static readonly Lazy<IReadOnlyList<Reading>> Readings = new(() => ShapeScan.Read(RepoRoot.Path, RepoRoot.Projects));

    private static readonly Lazy<ShapeKnown> Known = new(() => new ShapeKnown(RepoRoot.KnownList("shape.known.txt")));

    [TestMethod]
    public void TypesStayShort() => Check("type-lines", TypeLines);

    [TestMethod]
    public void MethodsStayShort() => Check("method-lines", MethodLines);

    [TestMethod]
    public void MethodsStaySimple() => Check("complexity", Complexity);

    [TestMethod]
    public void ConstructorsStaySmall() => Check("ctor-params", CtorParams);

    [TestMethod]
    public void CodeBehindStaysShort() => Check("code-behind-lines", CodeBehindLines);

    [TestMethod]
    public void FoldersStaySmall() => Check("files", FolderFiles);

    private static void Check(string measure, int limit) =>
        Assert.AreEqual(string.Empty, Known.Value.Check(Readings.Value, measure, limit));
}

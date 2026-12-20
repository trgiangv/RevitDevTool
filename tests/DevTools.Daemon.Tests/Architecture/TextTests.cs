using DevTools.Tests.Architecture;

namespace DevTools.Daemon.Tests.Architecture;

[TestClass]
public sealed class TextTests
{
    private static readonly Lazy<IReadOnlyList<Reading>> Readings = new(() => Hit.Count(CommentText.Scan(RepoRoot.Path, RepoRoot.Projects)));

    private static readonly Lazy<ShapeKnown> Known = new(() => new ShapeKnown(RepoRoot.KnownList("text.known.txt")));

    [TestMethod]
    public void CodeHasNoComments() =>
        Assert.AreEqual(string.Empty, Known.Value.Check(Readings.Value, "comment", 0, "name the code instead; only '// ignore' in an empty catch stays"));
}

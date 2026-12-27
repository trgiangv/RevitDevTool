using System.Text.RegularExpressions;

namespace Build.Tests;

[TestClass]
public sealed class DocPathTests
{
    private static readonly string Root = ProductPathsTests.RepositoryRoot;

    private static readonly Regex Link = new(@"\]\((?!https?:|mailto:|#)([^)#\s]+)(?:#[^)]*)?\)", RegexOptions.Compiled);

    private static readonly Regex RepoPath = new(@"`((?:\.agents|\.github|docs|source|tests|scripts|samples|props)/[\w./-]*(?:\.\w+|/))(?:#[\w-]+)?`", RegexOptions.Compiled);

    [TestMethod]
    public void Links_resolve() =>
        AssertNone(Docs().SelectMany(doc => Dead(doc, Link, Path.GetDirectoryName(doc)!)));

    [TestMethod]
    public void Named_paths_exist() =>
        AssertNone(Docs().SelectMany(doc => Dead(doc, RepoPath, Root)));

    private static IEnumerable<string> Docs() =>
        new[] { "AGENTS.md", "docs/README.md", "docs/ARCHITECTURE.md", "docs/plans/README.md", "docs/plans/active/README.md", "docs/decisions/README.md" }
            .Select(path => Path.Combine(Root, path))
            .Concat(new[] { ".agents/skills", "docs/agents", "docs/product", "docs/architecture" }
                .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(Root, folder), "*.md", SearchOption.AllDirectories)));

    private static IEnumerable<string> Dead(string doc, Regex pattern, string from) =>
        pattern.Matches(File.ReadAllText(doc))
            .Select(match => match.Groups[1].Value)
            .Where(target => !Path.Exists(Path.Combine(from, target)))
            .Select(target => $"{Path.GetRelativePath(Root, doc)}: {target}");

    private static void AssertNone(IEnumerable<string> dead) =>
        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, dead));
}

namespace DevTools.Daemon.Tests.Architecture;

[TestClass]
public sealed class RuleTableTests
{
    private const string Rules = "docs/agents/code-rules.md";

    private static readonly Lazy<CheckNames> Names = new(() => new CheckNames(RepoRoot.Path));

    [TestMethod]
    public void RulesNameRealChecks() =>
        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, Names.Value.Missing(Rules)));
}

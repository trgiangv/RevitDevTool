using Build.Tools;

namespace Build.Tests.Architecture;

[TestClass]
public sealed class PythonRulesTests
{
    [TestMethod]
    public void No_inline_suppressions() =>
        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, PythonSuppressions.Find(Platform.Root)),
            "Fix the code, or put a per-file entry in ruff.toml or ty.toml.");

    [TestMethod]
    [DataRow("import x  # noqa", true)]
    [DataRow("import x  # noqa: F401", true)]
    [DataRow("x = y  # type: ignore[arg-type]", true)]
    [DataRow("x = y  # ty: ignore", true)]
    [DataRow("# pyright: reportMissingImports=false", true)]
    [DataRow("# fmt: off", true)]
    [DataRow("# ruff: noqa", true)]
    [DataRow("# coding: utf-8", false)]
    [DataRow("noqa_count = 0", false)]
    public void Suppression_is_found(string line, bool expected) =>
        Assert.AreEqual(expected, PythonSuppressions.IsSuppression(line));
}

using AcadDevTool.Adapters;

namespace AcadDevTool.Tests;

[TestClass]
public sealed class CommandLineHistoryTests
{
    [TestMethod]
    [DataRow("b a", "d c b a", "c\nd")]
    [DataRow("b a", "b a", "")]
    [DataRow("", "b a", "a\nb")]
    [DataRow("a a", "a a a", "a")]
    [DataRow("c b a", "d c b", "d")]
    [DataRow("c b a", "f e d", "d\ne\nf")]
    public void Added_lines_are_the_output(string before, string after, string expected) =>
        Assert.AreEqual(expected, CommandLineHistory.Added(Lines(before), Lines(after)));

    private static string[] Lines(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
}

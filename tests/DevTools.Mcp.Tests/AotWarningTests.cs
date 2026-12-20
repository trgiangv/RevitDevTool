using DevTools.Mcp.Tests.Support;
using DevTools.Tests.Aot;
using System.IO;
using System.Reflection;

namespace DevTools.Mcp.Tests;

[TestClass]
public sealed class AotWarningTests
{
    private static readonly string ListPath = Path.Combine(RepoRoot.Path, "tests", "DevTools.Mcp.Tests", "aot.known.txt");

    [TestMethod]
    public async Task Publish_warns_only_known()
    {
        var publish = await McpPublish.GetAsync();
        if (publish.SkipReason is { } reason)
            Assert.Inconclusive(reason);

        var found = AotWarnings.Parse(publish.Log);
        var known = AotWarnings.ReadKnown(ListPath);
        var listed = known.Select(line => line.Subject).ToHashSet();

        var unknown = AotWarnings.Unknown(publish.Log, known);
        var stale = listed.Where(subject => !found.ContainsKey(subject)).ToArray();

        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, unknown.Select(line => $"New AOT warning, fix the code or ask the owner for a line: {line}")));
        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, stale.Select(subject => $"Fixed, delete its line from aot.known.txt: {subject}")));
    }

    [TestMethod]
    public void Known_lines_name_tests()
    {
        var methods = typeof(AotWarningTests).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods())
            .Where(method => method.GetCustomAttribute<TestMethodAttribute>() is not null)
            .Select(method => method.Name)
            .ToHashSet();

        foreach (var line in AotWarnings.ReadKnown(ListPath))
        {
            Assert.IsTrue(methods.Contains(line.Test), $"aot.known.txt names test '{line.Test}' for {line.Subject}, but no test has that name.");
            Assert.IsTrue(line.Decision.StartsWith("ADR ", StringComparison.Ordinal) && line.Reason.Length > 0, $"Bad line for {line.Subject}: needs a reason and an ADR number.");
        }
    }
}

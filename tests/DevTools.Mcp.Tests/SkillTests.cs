using DevTools.Mcp.Tests.Support;
using ModelContextProtocol.Extensions.Skills;
using ModelContextProtocol.Protocol;
using System.Text.RegularExpressions;

namespace DevTools.Mcp.Tests;

[TestClass]
public sealed partial class SkillTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Every_skill_file_reads()
    {
        await using var session = await JitSession.StartAsync(TestContext.CancellationToken);
        var skills = await session.Client.ListSkillsAsync(cancellationToken: TestContext.CancellationToken);

        Assert.IsNotEmpty(skills);
        foreach (var skill in skills)
        {
            foreach (var file in skill.Resources.Entries!)
                Assert.IsNotEmpty(await ReadAsync(session, skill, file.Uri));
        }
    }

    [TestMethod]
    public async Task Skill_links_resolve()
    {
        await using var session = await JitSession.StartAsync(TestContext.CancellationToken);
        var skills = await session.Client.ListSkillsAsync(cancellationToken: TestContext.CancellationToken);

        foreach (var skill in skills)
        {
            var files = skill.Resources.Entries!.Select(file => file.Uri).ToHashSet(StringComparer.Ordinal);
            var linked = Link().Matches(await ReadAsync(session, skill, skill.Uri))
                .Select(match => new Uri(new Uri(skill.Uri), match.Groups[1].Value).ToString())
                .Append(skill.Uri)
                .ToHashSet(StringComparer.Ordinal);

            Assert.IsTrue(files.SetEquals(linked), $"{skill.Name}: files {string.Join(", ", files)}; linked {string.Join(", ", linked)}");
        }
    }

    private async Task<string> ReadAsync(JitSession session, Skill skill, string uri)
    {
        var result = await session.Client.ReadSkillResourceAsync(skill, uri, cancellationToken: TestContext.CancellationToken);
        return result.Contents.OfType<TextResourceContents>().Single().Text;
    }

    [GeneratedRegex(@"\]\(([^)#]+)[^)]*\)")]
    private static partial Regex Link();
}

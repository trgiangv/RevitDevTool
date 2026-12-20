namespace DevTools.Tests.Architecture;

internal sealed record SourcePath(string Relative, string Full);

internal sealed record Hit(string Path, string Measure, string Detail)
{
    public static IReadOnlyList<Reading> Count(IEnumerable<Hit> hits) =>
        hits.GroupBy(hit => (hit.Path, hit.Measure))
            .Select(group => new Reading(group.Key.Path, group.Key.Measure, group.Count(), string.Join("; ", group.Take(3).Select(hit => hit.Detail))))
            .ToList();
}

internal static class ProjectFiles
{
    public static IEnumerable<SourcePath> Of(string repoRoot, string project, string pattern)
    {
        var directory = System.IO.Path.Combine(repoRoot, "source", project);
        foreach (var full in Directory.EnumerateFiles(directory, pattern, SearchOption.AllDirectories))
        {
            var inside = System.IO.Path.GetRelativePath(directory, full).Replace('\\', '/');
            if (!inside.StartsWith("bin/", StringComparison.Ordinal) && !inside.StartsWith("obj/", StringComparison.Ordinal))
            {
                yield return new SourcePath($"source/{project}/{inside}", full);
            }
        }
    }
}

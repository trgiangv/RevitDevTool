using System.Text.RegularExpressions;

namespace DevTools.Tests.Architecture;

internal sealed class KnownDecision
{
    private static readonly Regex AdrPattern = new(@"^ADR (\d{4})$", RegexOptions.CultureInvariant);

    private readonly HashSet<string> _decisions;

    public KnownDecision(string knownPath)
    {
        var folder = DecisionsFolder(knownPath);
        _decisions = folder.Length > 0
            ? Directory.EnumerateFiles(folder, "*.md")
                .Select(System.IO.Path.GetFileName)
                .Where(name => name is not null && name.Length > 5 && name[4] == '-')
                .Select(name => name!.Substring(0, 4))
                .ToHashSet(StringComparer.Ordinal)
            : [];
    }

    public string? Validate(string fileName, string line, string reason, string adr)
    {
        if (reason.Length == 0)
        {
            return $"Missing reason in {fileName}: {line}";
        }

        var match = AdrPattern.Match(adr);
        if (!match.Success)
        {
            return $"Missing or bad ADR in {fileName} (expected 'ADR NNNN'): {line}";
        }

        var number = match.Groups[1].Value;
        return _decisions.Contains(number)
            ? null
            : $"Unknown ADR {number} in {fileName} (no docs/decisions/{number}-*.md): {line}";
    }

    private static string DecisionsFolder(string knownPath)
    {
        var directory = new DirectoryInfo(System.IO.Path.GetDirectoryName(knownPath)!);
        while (directory is not null && !Directory.Exists(System.IO.Path.Combine(directory.FullName, "docs", "decisions")))
        {
            directory = directory.Parent;
        }

        return directory is not null
            ? System.IO.Path.Combine(directory.FullName, "docs", "decisions")
            : string.Empty;
    }
}

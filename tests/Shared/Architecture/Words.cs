using System.Text.RegularExpressions;

namespace DevTools.Tests.Architecture;

internal sealed record BannedWord(string Label, string[] Parts, bool SuffixOnly);

internal static class Words
{
    private static readonly Regex Part = new("[A-Z]+(?![a-z])|[A-Z]?[a-z]+|[0-9]+", RegexOptions.CultureInvariant);

    private static readonly Regex Backticked = new("`([^`]+)`", RegexOptions.CultureInvariant);

    private static readonly string[][] Banned = [["shim"], ["gate"], ["tick"], ["search", "set"]];

    public static IEnumerable<string> BannedIn(string text)
    {
        var words = Split(text);
        foreach (var phrase in Banned)
        {
            if (ContainsPhrase(words, phrase))
            {
                yield return string.Join(" ", phrase);
            }
        }
    }

    public static IReadOnlyList<BannedWord> ReadGlossary(string glossaryPath)
    {
        var lines = File.ReadAllLines(glossaryPath);
        var inGlossary = false;
        var inTable = false;
        var rules = new List<BannedWord>();

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (inGlossary)
                {
                    break;
                }

                inGlossary = string.Equals(line, "## Glossary", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inGlossary)
            {
                continue;
            }

            if (!inTable)
            {
                if (line.StartsWith("| Banned in type names |", StringComparison.OrdinalIgnoreCase))
                {
                    inTable = true;
                }

                continue;
            }

            if (!line.StartsWith("|", StringComparison.Ordinal))
            {
                break;
            }

            if (line.Contains("---", StringComparison.Ordinal))
            {
                continue;
            }

            var cell = line.Trim('|').Split('|')[0];
            foreach (Match match in Backticked.Matches(cell))
            {
                var token = match.Groups[1].Value.Trim();
                var suffixOnly = token.StartsWith("-", StringComparison.Ordinal);
                var parts = Split(suffixOnly ? token.Substring(1) : token);
                if (parts.Length > 0)
                {
                    rules.Add(new BannedWord(token, parts, suffixOnly));
                }
            }
        }

        return rules.Count > 0
            ? rules
            : throw new InvalidDataException($"No banned words table found under '## Glossary' in {glossaryPath}");
    }

    public static IEnumerable<string> BannedInTypeName(string typeName, IReadOnlyList<BannedWord> rules)
    {
        var words = Split(typeName);
        foreach (var rule in rules)
        {
            var hit = rule.SuffixOnly
                ? EndsWithPhrase(words, rule.Parts)
                : ContainsPhrase(words, rule.Parts);
            if (hit)
            {
                yield return rule.Label;
            }
        }
    }

    private static string[] Split(string text) =>
        Part.Matches(text).Cast<Match>().Select(match => match.Value.ToLowerInvariant()).ToArray();

    private static bool ContainsPhrase(string[] words, string[] phrase)
    {
        for (var start = 0; start + phrase.Length <= words.Length; start++)
        {
            if (words.Skip(start).Take(phrase.Length).SequenceEqual(phrase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool EndsWithPhrase(string[] words, string[] phrase) =>
        words.Length >= phrase.Length && words.Skip(words.Length - phrase.Length).SequenceEqual(phrase);
}

using System.IO;
using System.Text.RegularExpressions;

namespace DevTools.Tests.Aot;

internal sealed record KnownWarning(string Subject, string Reason, string Test, string Decision);

internal static partial class AotWarnings
{
    [GeneratedRegex(@"(?:warning|error) (?<code>IL[23]\d{3}): (?<rest>.*)$")]
    private static partial Regex WarningLine();

    [GeneratedRegex(@"Assembly '(?<name>[^']+)'")]
    private static partial Regex AssemblyName();

    public static Dictionary<string, string> Parse(string log)
    {
        var found = new Dictionary<string, string>();
        foreach (var text in log.Split('\n').Select(item => item.TrimEnd('\r')))
        {
            var match = WarningLine().Match(text);
            if (!match.Success)
                continue;

            found.TryAdd($"{Assembly(match.Groups["rest"].Value)} | {match.Groups["code"].Value}", text);
        }

        return found;
    }

    public static List<KnownWarning> ReadKnown(string path) =>
        File.ReadAllLines(path)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .Select(line => line.Split('|').Select(part => part.Trim()).ToArray())
            .Select(parts => new KnownWarning($"{parts[0]} | {parts[1]}", parts[2], parts[3], parts[4]))
            .ToList();

    public static IEnumerable<string> Unknown(string log, IEnumerable<KnownWarning> known)
    {
        var listed = known.Select(line => line.Subject).ToHashSet();
        return Parse(log).Where(item => !listed.Contains(item.Key)).Select(item => item.Value);
    }

    private static string Assembly(string rest)
    {
        if (AssemblyName().Match(rest) is { Success: true } named)
            return named.Groups["name"].Value;

        var member = rest.Split(':')[0];
        return member.Contains('.') ? member[..member.IndexOf('.')] : member;
    }
}

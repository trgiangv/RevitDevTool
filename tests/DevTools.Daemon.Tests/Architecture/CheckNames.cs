using System.Text.RegularExpressions;

namespace DevTools.Daemon.Tests.Architecture;

internal sealed class CheckNames(string root)
{
    private static readonly Regex Backticked = new("`([^`]+)`", RegexOptions.Compiled);

    private readonly Lazy<string> _tests = new(() => ReadAll(System.IO.Path.Combine(root, "tests")));

    public IEnumerable<string> Missing(string table)
    {
        foreach (var cell in CheckCells(table).Where(cell => cell != "review"))
        {
            foreach (var problem in Problems(cell))
            {
                yield return $"{table}: {problem}";
            }
        }
    }

    private static string ReadAll(string folder) => string.Join("\n", Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
        .Where(path => !path.Contains($"{System.IO.Path.DirectorySeparatorChar}obj{System.IO.Path.DirectorySeparatorChar}")
            && !path.Contains($"{System.IO.Path.DirectorySeparatorChar}bin{System.IO.Path.DirectorySeparatorChar}"))
        .Select(File.ReadAllText));

    private IEnumerable<string> CheckCells(string table) => File.ReadAllLines(System.IO.Path.Combine(root, table))
        .Where(line => line.StartsWith("|", StringComparison.Ordinal) && !line.Contains("---"))
        .Select(line => line.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray())
        .Where(cells => cells.Length > 1 && cells[0] != "Rule")
        .Select(cells => cells[cells.Length - 1]);

    private IEnumerable<string> Problems(string cell)
    {
        var tokens = Backticked.Matches(cell).Select(match => match.Groups[1].Value).ToList();
        if (tokens.Count == 0)
        {
            yield return $"'{cell}' names no check";
        }

        foreach (var token in tokens.Where(token => !Exists(token)))
        {
            yield return $"check `{token}` does not exist";
        }
    }

    private bool Exists(string token)
    {
        if (token.Contains('/'))
        {
            return File.Exists(System.IO.Path.Combine(root, token));
        }

        var parts = token.Split('.');
        var hasType = Regex.IsMatch(_tests.Value, $@"\bclass {Regex.Escape(parts[0])}\b");
        return parts.Length == 1
            ? hasType
            : hasType && Regex.IsMatch(_tests.Value, $@"\b{Regex.Escape(parts[1])}\s*\(");
    }
}

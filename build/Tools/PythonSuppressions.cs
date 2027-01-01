using System.Text.RegularExpressions;

namespace Build.Tools;

/// <summary>
///     The inline switches that would turn a Python check off. An exception belongs in <c>ruff.toml</c> or <c>ty.toml</c>,
///     where a reviewer sees it.
/// </summary>
public static partial class PythonSuppressions
{
    public static readonly string[] Folders =
    [
        "source/RevitDevTool.PyTest/src",
        "source/RevitDevTool.PyTest/tests/plugin",
        "source/RevitDevTool.PyTest/tests/golden",
        "source/DevTools.Execution/Resources/scripts"
    ];

    private static readonly string[] Configs = ["ruff.toml", ".ruff.toml", "ty.toml", "pyproject.toml"];

    public static IReadOnlyList<string> Find(string root) => Folders.SelectMany(folder => Scan(root, folder)).ToArray();

    public static bool IsSuppression(string line) => Switch().IsMatch(line);

    private static IEnumerable<string> Scan(string root, string folder)
    {
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, folder), "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (Configs.Contains(Path.GetFileName(file))) yield return $"{relative}: a nested check config";
            if (!file.EndsWith(".py", StringComparison.Ordinal)) continue;

            var number = 0;
            foreach (var line in File.ReadLines(file))
            {
                number++;
                if (IsSuppression(line)) yield return $"{relative}:{number}: {line.Trim()}";
            }
        }
    }

    [GeneratedRegex(@"#.*\b(noqa\b|type:\s*ignore|ty:\s*ignore|pyright:|fmt:\s*(off|skip)|isort:\s*(off|skip)|ruff:\s*(noqa|disable|isort))", RegexOptions.IgnoreCase)]
    private static partial Regex Switch();
}

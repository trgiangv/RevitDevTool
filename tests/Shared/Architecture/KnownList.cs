namespace DevTools.Tests.Architecture;

internal sealed class KnownList
{
    private readonly string _name;
    private readonly List<string> _subjects = [];
    private readonly List<string> _errors = [];

    public KnownList(string path)
    {
        _name = System.IO.Path.GetFileName(path);
        var decision = new KnownDecision(path);
        foreach (var line in File.ReadAllLines(path).Select(text => text.Trim()).Where(text => text.Length > 0))
        {
            var parts = line.Split('|').Select(part => part.Trim()).ToArray();
            if (parts.Length != 3 || parts[0].Length == 0)
            {
                _errors.Add($"Bad known line in {_name}, expected '<subject> | <reason> | ADR <number>': {line}");
                continue;
            }

            _subjects.Add(parts[0]);
            var error = decision.Validate(_name, line, parts[1], parts[2]);
            if (error is not null)
            {
                _errors.Add(error);
            }
        }
    }

    public string Check(
        IEnumerable<string> found,
        Func<string, bool> inScope,
        string noun,
        string advice = "split or move the code, or add a line with a reason")
    {
        var known = _subjects.Where(inScope).ToList();
        var current = found.ToList();
        var lines = _errors
            .Concat(current.Except(known).Select(line => $"New {noun}: {line}; {advice}"))
            .Concat(known.Except(current).Select(line => $"Fixed, delete its line from {_name}: {line}"));

        return string.Join(Environment.NewLine, lines);
    }
}

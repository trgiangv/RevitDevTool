namespace DevTools.Tests.Architecture;

internal sealed class ShapeKnown
{
    private readonly string _name;
    private readonly List<Reading> _lines = [];
    private readonly List<string> _errors = [];

    public ShapeKnown(string path)
    {
        _name = System.IO.Path.GetFileName(path);
        var decision = new KnownDecision(path);
        foreach (var line in File.ReadAllLines(path).Select(text => text.Trim()).Where(text => text.Length > 0))
        {
            var parts = line.Split('|').Select(part => part.Trim()).ToArray();
            if (parts.Length != 5 || parts[0].Length == 0 || parts[1].Length == 0 || !int.TryParse(parts[2], out var number))
            {
                _errors.Add($"Bad known line in {_name}, expected '<path> | <measure> | <number> | <reason> | ADR <number>': {line}");
                continue;
            }

            _lines.Add(new Reading(parts[0], parts[1], number));
            var error = decision.Validate(_name, line, parts[3], parts[4]);
            if (error is not null)
            {
                _errors.Add(error);
            }
        }
    }

    public string Check(
        IEnumerable<Reading> readings,
        string measure,
        int limit,
        string advice = "split or move the code, or add a line with a reason")
    {
        var over = readings.Where(reading => reading.Measure == measure && reading.Number > limit).ToDictionary(reading => reading.Path);
        var known = _lines.Where(line => line.Measure == measure).ToDictionary(line => line.Path);

        var lines = _errors
            .Concat(over.Values.OrderBy(reading => reading.Path, StringComparer.Ordinal).Select(reading => Verdict(reading, known, limit, advice)))
            .Concat(known.Values.Where(line => !over.ContainsKey(line.Path)).Select(line => $"Fixed, delete its line from {_name}: {line.Path} | {measure} | {line.Number}"))
            .Where(text => text.Length > 0);

        return string.Join(Environment.NewLine, lines);
    }

    private string Verdict(Reading reading, Dictionary<string, Reading> known, int limit, string advice)
    {
        var detail = reading.Detail.Length > 0 ? $" ({reading.Detail})" : string.Empty;
        if (!known.TryGetValue(reading.Path, out var listed))
        {
            var over = limit > 0 ? $" over {limit}" : string.Empty;
            return $"New: {reading.Path} {reading.Measure} {reading.Number}{over}{detail}; {advice}";
        }

        if (reading.Number > listed.Number)
        {
            return $"Higher: {reading.Path} {reading.Measure} is {reading.Number}, listed {listed.Number}{detail}; {advice}";
        }

        return reading.Number < listed.Number ? $"Lower the number to {reading.Number} in {_name}: {reading.Path} {reading.Measure}, listed {listed.Number}" : string.Empty;
    }
}

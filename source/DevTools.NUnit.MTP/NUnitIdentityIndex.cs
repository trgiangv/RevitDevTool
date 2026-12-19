using DevTools.NUnit.Runtime;
using DevTools.Testing.Abstractions.Contracts;
using static DevTools.NUnit.Runtime.NUnitNameSyntax;

namespace DevTools.NUnit.MTP;

internal enum NUnitIdentityKind
{
    Leaf,
    Group,
    Unknown,
}

internal readonly struct NUnitIdentityHit(NUnitIdentityKind kind, IReadOnlyList<TestDiscoveredTest> leaves)
{
    public NUnitIdentityKind Kind { get; } = kind;

    public IReadOnlyList<TestDiscoveredTest> Leaves { get; } = leaves;

    public static NUnitIdentityHit Unknown { get; } = new(NUnitIdentityKind.Unknown, []);

    public static NUnitIdentityHit Leaf(TestDiscoveredTest test) =>
        new(NUnitIdentityKind.Leaf, [test]);

    public static NUnitIdentityHit Group(IReadOnlyList<TestDiscoveredTest> leaves) =>
        new(NUnitIdentityKind.Group, leaves);
}

/// <summary>
/// Tree of identities this testhost published. Inbound IDE uids resolve by
/// ordinal lookup of those strings (and their canon aliases). Grouping uids
/// (<c>Class.Method</c> / <c>Class.Method()</c>) are not stored as exact keys —
/// they expand from the method group map. Unknown uids stay unknown.
/// </summary>
internal sealed class NUnitIdentityIndex
{
    private readonly Dictionary<string, TestDiscoveredTest> _exact =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<TestDiscoveredTest>> _groups =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, TestDiscoveredTest> _byTestId =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> _publishedByName =
        new(StringComparer.Ordinal);
    private readonly List<TestDiscoveredTest> _published = [];

    private NUnitIdentityIndex(IReadOnlyList<TestDiscoveredTest> leaves)
    {
        Leaves = leaves;
        foreach (var test in leaves)
        {
            Index(test);
            Publish(test);
        }
    }

    public IReadOnlyList<TestDiscoveredTest> Leaves { get; }

    /// <summary>First leaf of each non-blank TestId, in discovery order.</summary>
    public IReadOnlyList<TestDiscoveredTest> PublishedLeaves => _published;

    public TestDiscoveredTest? FindByTestId(string testId) =>
        _byTestId.TryGetValue(testId, out var leaf) ? leaf : null;

    /// <summary>Positions in <see cref="PublishedLeaves"/> whose identity equals the result, ascending.</summary>
    public IReadOnlyList<int> PublishedLeavesIdentifiedBy(TestCaseResult result)
    {
        var positions = new SortedSet<int>();
        AddPublished(positions, result.TestId);
        AddPublished(positions, result.FullName);
        return positions.ToList();
    }

    public static NUnitIdentityIndex Build(IReadOnlyList<TestDiscoveredTest>? leaves) =>
        new(leaves ?? []);

    public IReadOnlyList<TestDiscoveredTest> Select(IReadOnlyList<string> uids)
    {
        var selected = new List<TestDiscoveredTest>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var uid in Distinct(uids))
        {
            selected.AddRange(Resolve(uid).Leaves.Where(leaf => seen.Add(leaf.TestId)));
        }

        return selected;
    }

    public NUnitIdentityHit Resolve(string uid)
    {
        if (string.IsNullOrWhiteSpace(uid))
            return NUnitIdentityHit.Unknown;

        uid = uid.Trim();
        var canon = Canonicalize(uid);
        if (TryExact(uid, out var hit) || TryExact(canon, out hit))
            return NUnitIdentityHit.Leaf(hit);

        return _groups.TryGetValue(NUnitTestNameParser.GroupKey(uid), out var grouped)
            ? NUnitIdentityHit.Group(grouped)
            : NUnitIdentityHit.Unknown;
    }

    private void Index(TestDiscoveredTest test)
    {
        if (string.IsNullOrWhiteSpace(test.TestId))
            return;

        AddExact(test.TestId, test);
        AddExact(test.FullName, test);
        if (test.DisplayName is { Length: > 0 } && ContainsAtDepthZero(test.DisplayName, ArgOpen))
            AddExact(test.DisplayName, test);

        AddGroup(NUnitTestNameParser.GroupKey(
            test.TestId, test.MethodName, test.TypeName, test.Namespace), test);
    }

    private void Publish(TestDiscoveredTest test)
    {
        if (string.IsNullOrWhiteSpace(test.TestId) || !_byTestId.TryAdd(test.TestId, test))
            return;

        var position = _published.Count;
        _published.Add(test);
        AddPublishedName(test.TestId, position);
        AddPublishedName(test.FullName, position);
    }

    private void AddPublishedName(string? name, int position)
    {
        if (name is not { Length: > 0 })
            return;

        var key = Canonicalize(name);
        if (!_publishedByName.TryGetValue(key, out var positions))
        {
            positions = [];
            _publishedByName[key] = positions;
        }

        if (positions.Count == 0 || positions[^1] != position)
            positions.Add(position);
    }

    private void AddPublished(SortedSet<int> positions, string? name)
    {
        if (name is not { Length: > 0 })
            return;

        if (_publishedByName.TryGetValue(Canonicalize(name), out var found))
            positions.UnionWith(found);
    }

    private bool TryExact(string uid, out TestDiscoveredTest test) =>
        _exact.TryGetValue(uid, out test!);

    private void AddExact(string? key, TestDiscoveredTest test)
    {
        if (key is not { Length: > 0 })
            return;
        var trimmed = key.Trim();
        if (!_exact.ContainsKey(trimmed))
            _exact[trimmed] = test;
        var canon = Canonicalize(trimmed);
        if (!string.Equals(canon, trimmed, StringComparison.Ordinal) && !_exact.ContainsKey(canon))
            _exact[canon] = test;
    }

    private void AddGroup(string key, TestDiscoveredTest test)
    {
        if (!_groups.TryGetValue(key, out var leaves))
        {
            leaves = [];
            _groups[key] = leaves;
        }

        if (leaves.All(existing => !string.Equals(existing.TestId, test.TestId, StringComparison.Ordinal)))
            leaves.Add(test);
    }

    private static IEnumerable<string> Distinct(IReadOnlyList<string>? values)
    {
        if (values is null)
            yield break;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in values)
        {
            if (string.IsNullOrWhiteSpace(value))
                continue;
            var id = value.Trim();
            if (seen.Add(id))
                yield return id;
        }
    }
}

/// <summary>
/// Host results of one fold, keyed once by canonical identity so a leaf finds its results
/// by lookup. A stub id (<c>Class.Method</c>) also scans the results that start with its
/// class before the full pattern runs, so the answers equal matching each result against the leaf one by one.
/// </summary>
internal sealed class NUnitHostResults
{
    private readonly IReadOnlyList<TestCaseResult> _results;
    private readonly Dictionary<string, List<int>> _byIdOrName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> _byParent = new(StringComparer.Ordinal);

    public NUnitHostResults(IReadOnlyList<TestCaseResult> results)
    {
        _results = results;
        for (var i = 0; i < results.Count; i++)
        {
            Add(_byIdOrName, results[i].TestId, i);
            Add(_byIdOrName, results[i].FullName, i);
            Add(_byParent, results[i].ParentTestId, i);
        }
    }

    public IReadOnlyList<int> ForLeaf(TestDiscoveredTest leaf)
    {
        var hits = new SortedSet<int>();
        AddExact(hits, leaf.TestId);
        AddExact(hits, leaf.FullName);
        AddCollapsed(hits, leaf.TestId);
        if (leaf.FullName is { Length: > 0 })
            AddCollapsed(hits, leaf.FullName);
        return hits.ToList();
    }

    public bool HasCollapsedMatch(string requestedId)
    {
        var hits = new SortedSet<int>();
        AddCollapsed(hits, requestedId);
        return hits.Count > 0;
    }

    private static void Add(Dictionary<string, List<int>> map, string? name, int position)
    {
        if (name is not { Length: > 0 })
            return;

        var key = Canonicalize(name);
        if (!map.TryGetValue(key, out var positions))
        {
            positions = [];
            map[key] = positions;
        }

        if (positions.Count == 0 || positions[^1] != position)
            positions.Add(position);
    }

    private void AddExact(SortedSet<int> hits, string? name)
    {
        if (name is not { Length: > 0 })
            return;

        if (_byIdOrName.TryGetValue(Canonicalize(name), out var found))
            hits.UnionWith(found);
    }

    private void AddCollapsed(SortedSet<int> hits, string? requestedId)
    {
        if (string.IsNullOrWhiteSpace(requestedId))
            return;

        var key = Canonicalize(requestedId!.Trim());
        if (key.Length > 0)
        {
            if (_byIdOrName.TryGetValue(key, out var named))
                hits.UnionWith(named);
            if (_byParent.TryGetValue(key, out var parented))
                hits.UnionWith(parented);
        }

        if (NUnitCollapsedSelection.ExpansionPrefix(requestedId) is not { } prefix)
            return;

        for (var i = 0; i < _results.Count; i++)
        {
            var result = _results[i];
            if (!StartsWith(result.TestId, prefix) && !StartsWith(result.FullName, prefix))
                continue;
            if (NUnitCollapsedSelection.Matches(requestedId, result.TestId, result.FullName, result.ParentTestId))
                hits.Add(i);
        }
    }

    private static bool StartsWith(string? value, string prefix) =>
        value is not null && value.StartsWith(prefix, StringComparison.Ordinal);
}

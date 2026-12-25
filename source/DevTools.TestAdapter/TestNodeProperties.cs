using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Runtime;
using Microsoft.Testing.Platform.Extensions.Messages;
using System.Runtime.CompilerServices;

namespace DevTools.TestAdapter;

internal static class TestNodeProperties
{
    public static void AddSource(List<IProperty> properties, TestSourceLocation? source)
    {
        if (source is null || string.IsNullOrWhiteSpace(source.File))
            return;

        var line = Math.Max(source.Line, 1);
        properties.Add(new TestFileLocationProperty(
            source.File,
            new LinePositionSpan(new LinePosition(line, 1), new LinePosition(line, 2048))));
    }

    private static void AddTraits(List<IProperty> properties, IReadOnlyList<TestTrait>? traits)
    {
        if (traits is null)
            return;

        properties.AddRange(traits.Select(trait => new TestMetadataProperty(trait.Name, trait.Value)));
    }

    private static void AddTiming(List<IProperty> properties, double durationMilliseconds)
    {
        var duration = TimeSpan.FromMilliseconds(Math.Max(durationMilliseconds, 0));
        var end = DateTimeOffset.UtcNow;
        properties.Add(new TimingProperty(new TimingInfo(end - duration, end, duration)));
    }

    private static void AddOutput(List<IProperty> properties, TestCaseResult result)
    {
        // PassedTestNodeStateProperty has no explanation slot; surface Assert.Pass /
        // success Message on stdout so IDE and MTP terminal show it with Console.
        var output = string.Equals(result.Outcome, TestOutcomes.Passed, StringComparison.Ordinal)
            ? TestRunTraceScope.Merge(result.Output, result.Message)
            : result.Output;

        if (output is null || string.IsNullOrWhiteSpace(output))
            return;

        properties.Add(new StandardOutputProperty(output));
    }

    private static void AddAttachments(List<IProperty> properties, IReadOnlyList<TestAttachment>? attachments)
    {
        if (attachments is null)
            return;

        foreach (var attachment in attachments)
        {
            if (attachment.Path is null || string.IsNullOrWhiteSpace(attachment.Path))
                continue;

            properties.Add(new FileArtifactProperty(
                new FileInfo(attachment.Path),
                displayName: attachment.Description ?? Path.GetFileName(attachment.Path),
                description: attachment.Description));
        }
    }

    private static IProperty ToStateProperty(TestCaseResult result) =>
        result.Outcome switch
        {
            TestOutcomes.Passed => PassedTestNodeStateProperty.CachedInstance,
            TestOutcomes.Skipped or TestOutcomes.Inconclusive => new SkippedTestNodeStateProperty(result.SkipReason ?? result.Message),
            TestOutcomes.Failed => new FailedTestNodeStateProperty(CreateException(result)),
            _ => new ErrorTestNodeStateProperty(CreateException(result)),
        };

    public static void AddCommonResultProperties(List<IProperty> properties, TestCaseResult result)
    {
        properties.Add(ToStateProperty(result));
        AddSource(properties, result.Source);
        AddTraits(properties, result.Traits);
        AddTiming(properties, result.DurationMilliseconds);
        AddOutput(properties, result);
        AddAttachments(properties, result.Attachments);
    }

    /// <summary>
    /// Sets the init-only members by reflection. A net8 test project gets MTP 3's netstandard2.0
    /// build, whose init setters have another signature than the net8 build this compiles against.
    /// </summary>
    private static TestNode CreateNode(string uid, string displayName, PropertyBag properties)
    {
        var node = (TestNode)Activator.CreateInstance(typeof(TestNode))!;
        InternalMembers.Property(typeof(TestNode), nameof(TestNode.Uid)).SetValue(node, new TestNodeUid(uid));
        InternalMembers.Property(typeof(TestNode), nameof(TestNode.DisplayName)).SetValue(node, displayName);
        InternalMembers.Property(typeof(TestNode), nameof(TestNode.Properties)).SetValue(node, properties);
        return node;
    }

    public static TestNode CreateErrorNode(string uid, string displayName, Exception exception)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(uid);
        ArgumentNullException.ThrowIfNull(exception);

        return CreateNode(
            uid,
            string.IsNullOrWhiteSpace(displayName) ? uid : displayName,
            new PropertyBag(new ErrorTestNodeStateProperty(exception)));
    }

    public static TestNode CreateStopNode(string sentence)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sentence);

        return CreateNode(
            "devtools.testadapter.stop",
            sentence,
            new PropertyBag(new ErrorTestNodeStateProperty()));
    }

    private static Exception CreateException(TestCaseResult result)
    {
        if (string.IsNullOrWhiteSpace(result.StackTrace))
            return new InvalidOperationException(result.Message ?? result.Outcome);

        return new InvalidOperationException($"{result.Message}{Environment.NewLine}{result.StackTrace}");
    }

    internal static TestNode ToDiscoveredNode(TestDiscoveredTest test, string? assemblyPath = null)
    {
        var properties = new List<IProperty> { DiscoveredTestNodeStateProperty.CachedInstance };
        AddMethodIdentifier(properties, test, assemblyPath);
        TestNodeProperties.AddSource(properties, test.Source);
        return CreateNode(
            OpaqueUid(test.TestId, test.FullName, test.DisplayName),
            test.DisplayName,
            new PropertyBag(properties));
    }

    internal static TestNode ToResultNode(
        TestCaseResult result,
        string? assemblyPath = null,
        IReadOnlyList<TestDiscoveredTest>? discovered = null)
    {
        var properties = new List<IProperty>();
        TestNodeProperties.AddCommonResultProperties(properties, result);
        AddMethodIdentifier(properties, FindDiscovered(discovered, result), assemblyPath);

        return CreateNode(
            OpaqueUid(result.TestId, result.FullName, result.DisplayName),
            result.DisplayName,
            new PropertyBag(properties));
    }

    private static readonly ConditionalWeakTable<IReadOnlyList<TestDiscoveredTest>, Dictionary<string, TestDiscoveredTest>> DiscoveredById = new();

    private static TestDiscoveredTest? FindDiscovered(
        IReadOnlyList<TestDiscoveredTest>? discovered,
        TestCaseResult result)
    {
        if (discovered is null || discovered.Count == 0 || result.TestId is null)
            return null;

        var byId = DiscoveredById.GetValue(discovered, static list =>
        {
            var map = new Dictionary<string, TestDiscoveredTest>(StringComparer.Ordinal);
            foreach (var test in list)
            {
                if (test.TestId is not null)
                    map.TryAdd(test.TestId, test);
            }

            return map;
        });
        return byId.TryGetValue(result.TestId, out var found) ? found : null;
    }

    private static string OpaqueUid(string id, string? fullName, string name)
    {
        if (!string.IsNullOrWhiteSpace(id))
            return id;
        if (fullName is not null && !string.IsNullOrWhiteSpace(fullName))
            return fullName;
        return name;
    }

    private static void AddMethodIdentifier(
        List<IProperty> properties,
        TestDiscoveredTest? test,
        string? assemblyPath)
    {
        if (test is null)
            return;
        if (test.TypeName is null || string.IsNullOrWhiteSpace(test.TypeName)
            || test.MethodName is null || string.IsNullOrWhiteSpace(test.MethodName))
            return;

        properties.Add(new TestMethodIdentifierProperty(
            ResolveAssemblyFullName(assemblyPath),
            test.Namespace ?? string.Empty,
            test.TypeName,
            test.MethodName,
            test.MethodArity,
            ToParameterTypes(test.ParameterTypeFullNames),
            test.ReturnTypeFullName is null || string.IsNullOrWhiteSpace(test.ReturnTypeFullName)
                ? "System.Void"
                : test.ReturnTypeFullName));
    }

    private static string[] ToParameterTypes(IReadOnlyList<string>? types)
    {
        if (types is null || types.Count == 0)
            return [];
        if (types is string[] array)
            return array;
        return types.ToArray();
    }

    private static string ResolveAssemblyFullName(string? assemblyPath)
    {
        if (assemblyPath is not null && !string.IsNullOrWhiteSpace(assemblyPath) && File.Exists(assemblyPath))
        {
            try
            {
                return System.Reflection.AssemblyName.GetAssemblyName(assemblyPath).FullName;
            }
            catch
            {
                // Fall through to the file name.
            }
        }

        if (!string.IsNullOrWhiteSpace(assemblyPath))
            return Path.GetFileNameWithoutExtension(assemblyPath);

        return System.Reflection.Assembly.GetEntryAssembly()?.GetName().FullName ?? string.Empty;
    }
}

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DevTools.Tests.Architecture;

internal sealed record Reading(string Path, string Measure, int Number, string Detail = "");

internal static class ShapeScan
{
    private sealed record Parsed(string Path, SyntaxNode Root);

    public static IReadOnlyList<Reading> Read(string repoRoot, IEnumerable<string> projects)
    {
        var files = projects.SelectMany(project => Load(repoRoot, project)).ToList();
        var readings = TypeLines(files).Concat(CodeBehind(files)).Concat(FolderFiles(files)).Concat(files.SelectMany(Members));

        return readings
            .GroupBy(reading => (reading.Path, reading.Measure))
            .Select(group => new Reading(group.Key.Path, group.Key.Measure, group.Max(reading => reading.Number)))
            .ToList();
    }

    private static IEnumerable<Parsed> Load(string repoRoot, string project)
    {
        var directory = System.IO.Path.Combine(repoRoot, "source", project);
        foreach (var path in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
        {
            var relative = System.IO.Path.GetRelativePath(directory, path).Replace('\\', '/');
            if (relative.StartsWith("bin/", StringComparison.Ordinal) || relative.StartsWith("obj/", StringComparison.Ordinal))
            {
                continue;
            }

            yield return new Parsed($"source/{project}/{relative}", CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot());
        }
    }

    private static IEnumerable<(string Path, BaseTypeDeclarationSyntax Type)> TopTypes(Parsed file) =>
        file.Root.DescendantNodes()
            .OfType<BaseTypeDeclarationSyntax>()
            .Where(type => type.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax)
            .Select(type => (file.Path, type));

    private static IEnumerable<Reading> TypeLines(IEnumerable<Parsed> files) =>
        files.SelectMany(TopTypes)
            .GroupBy(entry => $"{(entry.Type.Parent as BaseNamespaceDeclarationSyntax)?.Name}.{entry.Type.Identifier.Text}")
            .Select(group => new Reading(
                $"{group.Select(entry => entry.Path).OrderBy(path => path, StringComparer.Ordinal).First()}::{group.First().Type.Identifier.Text}",
                "type-lines",
                group.Sum(entry => Lines(entry.Type))));

    private static IEnumerable<Reading> CodeBehind(IEnumerable<Parsed> files) =>
        files.Where(file => file.Path.EndsWith(".xaml.cs", StringComparison.Ordinal) || file.Path.EndsWith(".axaml.cs", StringComparison.Ordinal))
            .Select(file => new Reading(file.Path, "code-behind-lines", TopTypes(file).Sum(entry => Lines(entry.Type))));

    private static IEnumerable<Reading> FolderFiles(IEnumerable<Parsed> files) =>
        files.GroupBy(file => file.Path.Substring(0, file.Path.LastIndexOf('/')))
            .Select(group => new Reading(group.Key, "files", group.Count()));

    private static IEnumerable<Reading> Members(Parsed file)
    {
        foreach (var type in file.Root.DescendantNodes().OfType<TypeDeclarationSyntax>())
        {
            var typeName = string.Join(".", type.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(entry => entry.Identifier.Text));
            if (type is ClassDeclarationSyntax)
            {
                var counts = type.Members.OfType<ConstructorDeclarationSyntax>().Select(ctor => ctor.ParameterList.Parameters.Count)
                    .Append(type.ParameterList?.Parameters.Count ?? 0);
                yield return new Reading($"{file.Path}::{typeName}", "ctor-params", counts.Max());
            }

            foreach (var (name, node) in type.Members.SelectMany(Units))
            {
                var path = $"{file.Path}::{typeName}.{name}";
                yield return new Reading(path, "method-lines", Lines(node));
                yield return new Reading(path, "complexity", CognitiveComplexity.Of(node));
            }
        }
    }

    private static IEnumerable<(string Name, SyntaxNode Node)> Units(MemberDeclarationSyntax member) => member switch
    {
        ConstructorDeclarationSyntax => [(".ctor", member)],
        MethodDeclarationSyntax method => [(method.Identifier.Text, member)],
        BaseMethodDeclarationSyntax => [(member.Kind().ToString(), member)],
        BasePropertyDeclarationSyntax { AccessorList: { } list } property => list.Accessors.Select(accessor => ($"{PropertyName(property)}.{accessor.Keyword.Text}", (SyntaxNode)accessor)),
        BasePropertyDeclarationSyntax property => [(PropertyName(property), property)],
        _ => []
    };

    private static string PropertyName(BasePropertyDeclarationSyntax property) => property switch
    {
        PropertyDeclarationSyntax named => named.Identifier.Text,
        EventDeclarationSyntax named => named.Identifier.Text,
        _ => "this[]"
    };

    private static int Lines(SyntaxNode node) =>
        node.ToString().Split('\n').Count(line => line.Trim().Length > 0);
}

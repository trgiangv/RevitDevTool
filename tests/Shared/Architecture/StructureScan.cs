using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DevTools.Tests.Architecture;

internal static class StructureScan
{
    public static IReadOnlyList<string> NamespaceMismatches(string repoRoot, params string[] projects)
    {
        var results = new List<string>();
        foreach (var project in projects)
        {
            foreach (var file in ProjectFiles.Of(repoRoot, project, "*.cs"))
            {
                var expected = ExpectedNamespace(project, file.Relative);
                var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file.Full)).GetRoot();
                foreach (var actual in root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Select(ns => ns.Name.ToString()))
                {
                    if (!string.Equals(actual, expected, StringComparison.Ordinal))
                    {
                        results.Add($"namespace: {file.Relative} ({actual}, expected {expected})");
                    }
                }
            }
        }

        return results.Distinct().OrderBy(line => line, StringComparer.Ordinal).ToList();
    }

    public static IReadOnlyList<string> DuplicateTypeNames(string repoRoot, params string[] projects)
    {
        var declarations = new List<(string Name, string Namespace, string File)>();
        foreach (var project in projects)
        {
            foreach (var file in ProjectFiles.Of(repoRoot, project, "*.cs"))
            {
                var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file.Full)).GetRoot();
                foreach (var (name, ns) in TopLevelTypes(root))
                {
                    declarations.Add((name, ns, file.Relative));
                }
            }
        }

        return declarations
            .GroupBy(item => item.Name, StringComparer.Ordinal)
            .Where(group => group.Select(item => item.Namespace).Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(group =>
            {
                var files = string.Join(", ", group.Select(item => item.File).Distinct(StringComparer.Ordinal).OrderBy(path => path, StringComparer.Ordinal));
                return $"duplicate: {group.Key} ({files})";
            })
            .OrderBy(line => line, StringComparer.Ordinal)
            .ToList();
    }

    public static IReadOnlyList<string> BannedTypeNames(string repoRoot, string glossaryPath, params string[] projects)
    {
        var rules = Words.ReadGlossary(glossaryPath);
        var results = new List<string>();
        foreach (var project in projects)
        {
            foreach (var file in ProjectFiles.Of(repoRoot, project, "*.cs"))
            {
                var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file.Full)).GetRoot();
                foreach (var name in AllTypeNames(root).Distinct(StringComparer.Ordinal))
                {
                    var hits = Words.BannedInTypeName(name, rules).Distinct(StringComparer.Ordinal).OrderBy(word => word, StringComparer.Ordinal).ToList();
                    if (hits.Count > 0)
                    {
                        results.Add($"banned: {file.Relative}::{name} ({string.Join(", ", hits)})");
                    }
                }
            }
        }

        return results.Distinct().OrderBy(line => line, StringComparer.Ordinal).ToList();
    }

    public static IReadOnlyList<string> StaticClasses(string repoRoot, params string[] projects)
    {
        var results = new List<string>();
        foreach (var project in projects)
        {
            foreach (var file in ProjectFiles.Of(repoRoot, project, "*.cs"))
            {
                var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file.Full)).GetRoot();
                results.AddRange(root.DescendantNodes()
                    .OfType<ClassDeclarationSyntax>()
                    .Where(type => type.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax
                                   && type.Modifiers.Any(SyntaxKind.StaticKeyword))
                    .Select(type => $"static: {file.Relative}::{type.Identifier.Text}"));
            }
        }

        return results.Distinct().OrderBy(line => line, StringComparer.Ordinal).ToList();
    }

    private static string ExpectedNamespace(string project, string relative)
    {
        var prefix = $"source/{project}/";
        var inside = relative.Substring(prefix.Length);
        var slash = inside.LastIndexOf('/');
        if (slash < 0)
        {
            return project;
        }

        var segments = inside.Substring(0, slash)
            .Split('/')
            .Where(segment => segment.Length > 0 && !string.Equals(segment, "Views", StringComparison.Ordinal));

        return string.Join(".", new[] { project }.Concat(segments));
    }

    private static IEnumerable<(string Name, string Namespace)> TopLevelTypes(SyntaxNode root) =>
        root.DescendantNodes()
            .Where(node => node.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax)
            .Select(node => node switch
            {
                BaseTypeDeclarationSyntax type => (Name: type.Identifier.Text, Node: (SyntaxNode)type),
                DelegateDeclarationSyntax @delegate => (@delegate.Identifier.Text, @delegate),
                _ => (Name: string.Empty, Node: node)
            })
            .Where(item => item.Name.Length > 0)
            .Select(item => (item.Name, (item.Node.Parent as BaseNamespaceDeclarationSyntax)?.Name.ToString() ?? string.Empty));

    private static IEnumerable<string> AllTypeNames(SyntaxNode root) =>
        root.DescendantNodes().Select(node => node switch
        {
            BaseTypeDeclarationSyntax type => type.Identifier.Text,
            DelegateDeclarationSyntax @delegate => @delegate.Identifier.Text,
            _ => string.Empty
        }).Where(name => name.Length > 0);
}

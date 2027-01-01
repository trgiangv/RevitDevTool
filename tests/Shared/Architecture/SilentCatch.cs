using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DevTools.Tests.Architecture;

internal static class SilentCatch
{
    public static IEnumerable<Hit> Scan(string repoRoot, IEnumerable<string> projects) =>
        projects.SelectMany(project => ProjectFiles.Of(repoRoot, project, "*.cs").SelectMany(ScanFile));

    private static IEnumerable<Hit> ScanFile(SourcePath file) =>
        Find(File.ReadAllText(file.Full)).Select(line => new Hit(file.Relative, "silent-catch", $"line {line}"));

    public static IEnumerable<int> Find(string code) =>
        CSharpSyntaxTree.ParseText(code).GetRoot().DescendantNodes()
            .OfType<CatchClauseSyntax>()
            .Where(clause => CatchesEverything(clause) && !Rethrows(clause) && !UsesException(clause))
            .Select(clause => clause.GetLocation().GetLineSpan().StartLinePosition.Line + 1);

    private static bool CatchesEverything(CatchClauseSyntax clause) =>
        clause.Filter is null && clause.Declaration?.Type.ToString() is null or "Exception" or "System.Exception";

    private static bool Rethrows(CatchClauseSyntax clause) =>
        clause.Block.DescendantNodes().Any(node => node is ThrowStatementSyntax or ThrowExpressionSyntax);

    private static bool UsesException(CatchClauseSyntax clause) =>
        clause.Declaration?.Identifier.Text is { Length: > 0 } name
        && clause.Block.DescendantNodes().OfType<IdentifierNameSyntax>().Any(identifier => identifier.Identifier.Text == name);
}

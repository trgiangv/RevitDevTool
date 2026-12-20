using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DevTools.Tests.Architecture;

internal static class CommentText
{
    private static readonly SyntaxKind[] CommentKinds =
    [
        SyntaxKind.SingleLineCommentTrivia, SyntaxKind.MultiLineCommentTrivia,
        SyntaxKind.SingleLineDocumentationCommentTrivia, SyntaxKind.MultiLineDocumentationCommentTrivia
    ];

    public static IEnumerable<Hit> Scan(string repoRoot, IEnumerable<string> projects) =>
        projects.SelectMany(project => ProjectFiles.Of(repoRoot, project, "*.cs").SelectMany(ScanFile));

    private static IEnumerable<Hit> ScanFile(SourcePath file)
    {
        var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file.Full)).GetRoot();
        return root.DescendantTrivia()
            .Where(trivia => CommentKinds.Contains(trivia.Kind()) && !IsIgnore(trivia))
            .Select(trivia => new Hit(file.Relative, "comment", $"line {trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1}"));
    }

    private static bool IsIgnore(SyntaxTrivia trivia) =>
        trivia.ToString().Trim() == "// ignore" && trivia.Token.Parent is BlockSyntax { Statements.Count: 0, Parent: CatchClauseSyntax };
}

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DevTools.Tests.Architecture;

internal sealed class CognitiveComplexity : CSharpSyntaxWalker
{
    private int _nesting;

    private int Score { get; set; }

    public static int Of(SyntaxNode member)
    {
        var walker = new CognitiveComplexity();
        walker.Visit(member);
        return walker.Score;
    }

    public override void VisitIfStatement(IfStatementSyntax node)
    {
        Score += node.Parent is ElseClauseSyntax ? 1 : 1 + _nesting;
        Visit(node.Condition);
        Nested(node.Statement);
        if (node.Else is null)
        {
            return;
        }

        if (node.Else.Statement is IfStatementSyntax)
        {
            Visit(node.Else.Statement);
            return;
        }

        Score++;
        Nested(node.Else.Statement);
    }

    public override void VisitSwitchStatement(SwitchStatementSyntax node)
    {
        Hit();
        Visit(node.Expression);
        Nested(() => node.Sections.ToList().ForEach(Visit));
    }

    public override void VisitSwitchExpression(SwitchExpressionSyntax node)
    {
        Hit();
        Visit(node.GoverningExpression);
        Nested(() => node.Arms.ToList().ForEach(Visit));
    }

    public override void VisitForStatement(ForStatementSyntax node)
    {
        Hit();
        Visit(node.Declaration);
        node.Initializers.ToList().ForEach(Visit);
        Visit(node.Condition);
        node.Incrementors.ToList().ForEach(Visit);
        Nested(node.Statement);
    }

    public override void VisitForEachStatement(ForEachStatementSyntax node)
    {
        Hit();
        Visit(node.Expression);
        Nested(node.Statement);
    }

    public override void VisitWhileStatement(WhileStatementSyntax node)
    {
        Hit();
        Visit(node.Condition);
        Nested(node.Statement);
    }

    public override void VisitDoStatement(DoStatementSyntax node)
    {
        Hit();
        Nested(node.Statement);
        Visit(node.Condition);
    }

    public override void VisitCatchClause(CatchClauseSyntax node)
    {
        Hit();
        Visit(node.Filter);
        Nested(node.Block);
    }

    public override void VisitConditionalExpression(ConditionalExpressionSyntax node)
    {
        Hit();
        Visit(node.Condition);
        Nested(node.WhenTrue);
        Nested(node.WhenFalse);
    }

    public override void VisitGotoStatement(GotoStatementSyntax node)
    {
        Score++;
        base.VisitGotoStatement(node);
    }

    public override void VisitBinaryExpression(BinaryExpressionSyntax node)
    {
        if (IsLogical(node) && !(node.Parent is BinaryExpressionSyntax outer && IsLogical(outer)))
        {
            Score += Sequences(node);
        }

        base.VisitBinaryExpression(node);
    }

    public override void VisitSimpleLambdaExpression(SimpleLambdaExpressionSyntax node) => Nested(() => base.VisitSimpleLambdaExpression(node));

    public override void VisitParenthesizedLambdaExpression(ParenthesizedLambdaExpressionSyntax node) => Nested(() => base.VisitParenthesizedLambdaExpression(node));

    public override void VisitAnonymousMethodExpression(AnonymousMethodExpressionSyntax node) => Nested(() => base.VisitAnonymousMethodExpression(node));

    public override void VisitLocalFunctionStatement(LocalFunctionStatementSyntax node) => Nested(() => base.VisitLocalFunctionStatement(node));

    private static bool IsLogical(BinaryExpressionSyntax node) => node.IsKind(SyntaxKind.LogicalAndExpression) || node.IsKind(SyntaxKind.LogicalOrExpression);

    private static int Sequences(BinaryExpressionSyntax node)
    {
        var kinds = new List<SyntaxKind>();
        Collect(node, kinds);
        return kinds.Where((kind, index) => index == 0 || kinds[index - 1] != kind).Count();
    }

    private static void Collect(ExpressionSyntax node, List<SyntaxKind> kinds)
    {
        if (node is not BinaryExpressionSyntax binary || !IsLogical(binary))
        {
            return;
        }

        Collect(binary.Left, kinds);
        kinds.Add(binary.Kind());
        Collect(binary.Right, kinds);
    }

    private void Hit() => Score += 1 + _nesting;

    private void Nested(SyntaxNode node) => Nested(() => Visit(node));

    private void Nested(Action visit)
    {
        _nesting++;
        visit();
        _nesting--;
    }
}

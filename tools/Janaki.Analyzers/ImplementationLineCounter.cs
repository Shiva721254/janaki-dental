using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Janaki.Analyzers;

internal static class ImplementationLineCounter
{
    public const int MaxImplementationLines = 10;

    public static int CountLines(SyntaxNode bodyNode)
    {
        var lines = new HashSet<int>();
        var target = bodyNode is ArrowExpressionClauseSyntax arrow ? arrow.Expression : bodyNode;
        foreach (var token in target.DescendantTokens())
        {
            if (IsStandaloneBrace(token)) continue;
            AddTokenLines(lines, token);
        }
        return lines.Count;
    }

    public static Location? FindPackedStatementLocation(BlockSyntax block)
    {
        foreach (var descendant in block.DescendantNodesAndSelf())
        {
            var packed = FindPackedInContainer(descendant);
            if (packed is not null) return packed;
        }
        return null;
    }

    private static void AddTokenLines(HashSet<int> lines, SyntaxToken token)
    {
        var span = token.GetLocation().GetLineSpan();
        for (var line = span.StartLinePosition.Line; line <= span.EndLinePosition.Line; line++)
        {
            lines.Add(line);
        }
    }

    private static Location? FindPackedInContainer(SyntaxNode node) => node switch
    {
        BlockSyntax b => FindSameLineOverlap(b.Statements),
        SwitchSectionSyntax s => FindSameLineOverlap(s.Statements),
        _ => null
    };

    private static Location? FindSameLineOverlap(SyntaxList<StatementSyntax> statements)
    {
        var previousEndLine = -1;
        foreach (var stmt in statements)
        {
            var span = stmt.GetLocation().GetLineSpan();
            if (span.StartLinePosition.Line <= previousEndLine) return stmt.GetLocation();
            previousEndLine = span.EndLinePosition.Line;
        }
        return null;
    }

    private static bool IsStandaloneBrace(SyntaxToken token) =>
        token.IsKind(SyntaxKind.OpenBraceToken) || token.IsKind(SyntaxKind.CloseBraceToken);
}

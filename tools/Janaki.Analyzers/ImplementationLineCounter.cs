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
            var span = token.GetLocation().GetLineSpan();
            for (var line = span.StartLinePosition.Line; line <= span.EndLinePosition.Line; line++)
            {
                lines.Add(line);
            }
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

    private static Location? FindPackedInContainer(SyntaxNode node) => node switch
    {
        BlockSyntax b => FindDuplicateStartLine(b.Statements),
        SwitchSectionSyntax s => FindDuplicateStartLine(s.Statements),
        _ => null
    };

    private static Location? FindDuplicateStartLine(SyntaxList<StatementSyntax> statements)
    {
        var seenLines = new HashSet<int>();
        foreach (var stmt in statements)
        {
            var line = stmt.GetLocation().GetLineSpan().StartLinePosition.Line;
            if (!seenLines.Add(line)) return stmt.GetLocation();
        }
        return null;
    }

    private static bool IsStandaloneBrace(SyntaxToken token) =>
        token.IsKind(SyntaxKind.OpenBraceToken) || token.IsKind(SyntaxKind.CloseBraceToken);
}

using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Janaki.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MethodLengthAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            DiagnosticDescriptors.MethodTooLong,
            DiagnosticDescriptors.StatementPacking,
            DiagnosticDescriptors.SyntaxErrorFailClosed);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(
            GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxTreeAction(AnalyzeSyntaxTree);
    }

    private static void AnalyzeSyntaxTree(SyntaxTreeAnalysisContext context)
    {
        if (GeneratedPathFilter.IsExcluded(context.Tree)) return;
        if (ReportSyntaxErrorsIfAny(context)) return;
        var root = context.Tree.GetRoot(context.CancellationToken);
        foreach (var node in root.DescendantNodes())
        {
            AnalyzeExecutableNode(context, node);
        }
    }

    private static bool ReportSyntaxErrorsIfAny(SyntaxTreeAnalysisContext context)
    {
        var firstError = context.Tree
            .GetDiagnostics(context.CancellationToken)
            .FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        if (firstError is null) return false;
        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.SyntaxErrorFailClosed,
            firstError.Location));
        return true;
    }

    private static void AnalyzeExecutableNode(SyntaxTreeAnalysisContext context, SyntaxNode node)
    {
        var (name, body, location) = ExtractTarget(node);
        if (body is null || location is null) return;
        CheckBody(context, name, body, location);
    }

    private static void CheckBody(
        SyntaxTreeAnalysisContext context, string name, SyntaxNode body, Location location)
    {
        if (body is BlockSyntax block)
        {
            var packed = ImplementationLineCounter.FindPackedStatementLocation(block);
            if (packed is not null)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.StatementPacking, packed, name));
            }
        }
        var count = ImplementationLineCounter.CountLines(body);
        if (count > ImplementationLineCounter.MaxImplementationLines)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.MethodTooLong, location, name, count));
        }
    }

    private static (string Name, SyntaxNode? Body, Location? Location) ExtractTarget(SyntaxNode node)
    {
        var member = ExtractMemberTarget(node);
        return member.Body is not null ? member : ExtractNestedTarget(node);
    }

    private static (string Name, SyntaxNode? Body, Location? Location) ExtractMemberTarget(SyntaxNode node) =>
        node switch
        {
            MethodDeclarationSyntax m => (m.Identifier.Text, (SyntaxNode?)m.Body ?? m.ExpressionBody, m.Identifier.GetLocation()),
            ConstructorDeclarationSyntax c => (c.Identifier.Text, (SyntaxNode?)c.Body ?? c.ExpressionBody, c.Identifier.GetLocation()),
            DestructorDeclarationSyntax d => ("~" + d.Identifier.Text, (SyntaxNode?)d.Body ?? d.ExpressionBody, d.Identifier.GetLocation()),
            OperatorDeclarationSyntax o => ("operator " + o.OperatorToken.Text, (SyntaxNode?)o.Body ?? o.ExpressionBody, o.OperatorToken.GetLocation()),
            ConversionOperatorDeclarationSyntax co => ("conversion", (SyntaxNode?)co.Body ?? co.ExpressionBody, co.Type.GetLocation()),
            _ => (string.Empty, null, null)
        };

    private static (string Name, SyntaxNode? Body, Location? Location) ExtractNestedTarget(SyntaxNode node) =>
        node switch
        {
            AccessorDeclarationSyntax a => (a.Keyword.Text, (SyntaxNode?)a.Body ?? a.ExpressionBody, a.Keyword.GetLocation()),
            LocalFunctionStatementSyntax l => (l.Identifier.Text, (SyntaxNode?)l.Body ?? l.ExpressionBody, l.Identifier.GetLocation()),
            PropertyDeclarationSyntax p when p.ExpressionBody is not null => (p.Identifier.Text, p.ExpressionBody, p.Identifier.GetLocation()),
            IndexerDeclarationSyntax ix when ix.ExpressionBody is not null => ("this[]", ix.ExpressionBody, ix.ThisKeyword.GetLocation()),
            AnonymousFunctionExpressionSyntax f => ("lambda", (SyntaxNode?)f.Block ?? f.ExpressionBody, f.GetLocation()),
            _ => (string.Empty, null, null)
        };
}

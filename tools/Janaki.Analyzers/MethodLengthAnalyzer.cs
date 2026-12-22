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
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxTreeAction(AnalyzeSyntaxTree);
    }

    private static void AnalyzeSyntaxTree(SyntaxTreeAnalysisContext context)
    {
        if (GeneratedPathFilter.IsExcluded(context.Tree.FilePath)) return;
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

    private static (string Name, SyntaxNode? Body, Location? Location) ExtractTarget(SyntaxNode node) =>
        node switch
        {
            MethodDeclarationSyntax m => (m.Identifier.Text, (SyntaxNode?)m.Body ?? m.ExpressionBody, m.Identifier.GetLocation()),
            ConstructorDeclarationSyntax c => (c.Identifier.Text, (SyntaxNode?)c.Body ?? c.ExpressionBody, c.Identifier.GetLocation()),
            DestructorDeclarationSyntax d => ("~" + d.Identifier.Text, (SyntaxNode?)d.Body ?? d.ExpressionBody, d.Identifier.GetLocation()),
            AccessorDeclarationSyntax a => (a.Keyword.Text, (SyntaxNode?)a.Body ?? a.ExpressionBody, a.Keyword.GetLocation()),
            LocalFunctionStatementSyntax l => (l.Identifier.Text, (SyntaxNode?)l.Body ?? l.ExpressionBody, l.Identifier.GetLocation()),
            PropertyDeclarationSyntax p when p.ExpressionBody is not null => (p.Identifier.Text, p.ExpressionBody, p.Identifier.GetLocation()),
            AnonymousFunctionExpressionSyntax f when f.Block is not null => ("lambda", f.Block, f.GetLocation()),
            _ => (string.Empty, null, null)
        };
}

using System.Collections.Immutable;
using Janaki.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Janaki.Analyzer.Tests;

internal static class AnalyzerTestHarness
{
    public static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(
        string source,
        string filePath = "src/Sample.cs")
    {
        var tree = CSharpSyntaxTree.ParseText(source, path: filePath);
        var compilation = CreateCompilation(tree);
        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new MethodLengthAnalyzer());
        var withAnalyzers = compilation.WithAnalyzers(analyzers);
        return await withAnalyzers.GetAnalyzerDiagnosticsAsync();
    }

    private static CSharpCompilation CreateCompilation(SyntaxTree tree)
    {
        var refs = new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) };
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        return CSharpCompilation.Create("TestAssembly", [tree], refs, options);
    }
}

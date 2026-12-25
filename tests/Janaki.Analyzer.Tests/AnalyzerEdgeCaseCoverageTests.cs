using Janaki.Analyzers;
using Xunit;

namespace Janaki.Analyzer.Tests;

public sealed class AnalyzerEdgeCaseCoverageTests
{
    [Fact]
    public async Task ElevenLineDestructorFailsWithSS001()
    {
        var body = BuildStatements(11);
        var code = $"class C {{ ~C() {{\n{body}\n}} }}";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Contains(diags, d => d.Id == DiagnosticDescriptors.MethodLengthId);
    }

    [Fact]
    public async Task ElevenLineConversionOperatorFailsWithSS001()
    {
        var body = BuildStatements(10);
        var code = $"class C {{ public static implicit operator int(C c) {{\n{body}\nreturn 0;\n}} }}";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Contains(diags, d => d.Id == DiagnosticDescriptors.MethodLengthId);
    }

    [Fact]
    public async Task ElevenLineExpressionPropertyFailsWithSS001()
    {
        var expr = string.Join(" +\n", Enumerable.Range(1, 11).Select(_ => "1"));
        var code = $"class C {{ public int P =>\n{expr}; }}";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Contains(diags, d => d.Id == DiagnosticDescriptors.MethodLengthId);
    }

    [Fact]
    public async Task ElevenLineBlockLambdaFailsWithSS001()
    {
        var body = BuildStatements(11);
        var code = $"using System; class C {{ Action A = () => {{\n{body}\n}}; }}";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Contains(diags, d => d.Id == DiagnosticDescriptors.MethodLengthId);
    }

    [Fact]
    public async Task ElevenLineExpressionLambdaFailsWithSS001()
    {
        var expr = string.Join(" +\n", Enumerable.Range(1, 11).Select(_ => "x"));
        var code = $"using System; class C {{ Func<int, int> F = x =>\n{expr}; }}";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Contains(diags, d => d.Id == DiagnosticDescriptors.MethodLengthId);
    }

    [Fact]
    public async Task PackedStatementsInsideSwitchSectionFailWithSS002()
    {
        const string code = "class C { void M(int x) {\n switch (x)\n {\n case 1: Foo(); Bar(); break;\n }\n} void Foo(){} void Bar(){} }";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Contains(diags, d => d.Id == DiagnosticDescriptors.StatementPackingId);
    }

    [Fact]
    public async Task WindowsObjPathIsExcludedWhileObjectFolderIsAnalyzed()
    {
        var code = $"class C {{ void M() {{\n{BuildStatements(11)}\n}} }}";
        var excluded = await AnalyzerTestHarness.AnalyzeAsync(code, @"src\Janaki.Clinic.Api\obj\Debug\net10.0\Gen.g.cs");
        var analyzed = await AnalyzerTestHarness.AnalyzeAsync(code, "src/object/Service.cs");
        Assert.Empty(excluded);
        Assert.Contains(analyzed, d => d.Id == DiagnosticDescriptors.MethodLengthId);
    }

    private static string BuildStatements(int count) =>
        string.Join("\n", Enumerable.Range(1, count).Select(i => $"var x{i} = {i};"));
}

using System.Globalization;
using Janaki.Analyzers;
using Xunit;

namespace Janaki.Analyzer.Tests;

public sealed class MethodLengthAnalyzerTests
{
    [Fact]
    public async Task ZeroAndOneLineMethodsPass()
    {
        const string code = "class C { void Empty() { } int One() { return 1; } }";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Empty(diags);
    }

    [Fact]
    public async Task TenImplementationLinesWithCommentsAndBlanksPass()
    {
        var code = BuildMethodWithBodyLines(10, includeCommentsAndBlanks: true);
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Empty(diags);
    }

    [Fact]
    public async Task ElevenImplementationLinesFailWithSS001()
    {
        var code = BuildMethodWithBodyLines(11, includeCommentsAndBlanks: false);
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Contains(diags, d => d.Id == DiagnosticDescriptors.MethodLengthId);
    }

    [Fact]
    public async Task InlineCommentedCodeLineIsCountedAndFailsAtEleven()
    {
        var lines = Enumerable.Range(1, 11).Select(i => $"var x{i} = {i}; // inline");
        var code = $"class C {{ void M() {{\n{string.Join("\n", lines)}\n}} }}";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Contains(diags, d => d.Id == DiagnosticDescriptors.MethodLengthId);
    }

    [Fact]
    public async Task WrappedSignatureWithTenBodyLinesPasses()
    {
        var body = string.Join("\n", Enumerable.Range(1, 10).Select(i => $"var x{i} = {i};"));
        var code = $"class C {{\n void M(\n int a,\n int b)\n {{\n{body}\n }}\n}}";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Empty(diags);
    }

    [Fact]
    public async Task ElevenLineConstructorFailsWithSS001()
    {
        var body = string.Join("\n", Enumerable.Range(1, 11).Select(i => $"var x{i} = {i};"));
        var code = $"class C {{ public C() {{\n{body}\n}} }}";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Contains(diags, d => d.Id == DiagnosticDescriptors.MethodLengthId);
    }

    [Fact]
    public async Task ElevenLineAccessorFailsWithSS001()
    {
        var body = string.Join("\n", Enumerable.Range(1, 10).Select(i => $"var x{i} = {i};"));
        var code = $"class C {{ int P {{ get {{\n{body}\nreturn 1;\n}} }} }}";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Contains(diags, d => d.Id == DiagnosticDescriptors.MethodLengthId);
    }

    [Fact]
    public async Task ElevenLineExpressionBodyFailsWithSS001()
    {
        var expr = string.Join(" +\n", Enumerable.Range(1, 11).Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var code = $"class C {{ int M() =>\n{expr}; }}";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Contains(diags, d => d.Id == DiagnosticDescriptors.MethodLengthId);
    }

    [Fact]
    public async Task NestedLocalFunctionCountsInBothSelfAndEnclosing()
    {
        var inner = string.Join("\n", Enumerable.Range(1, 11).Select(i => $"var a{i} = {i};"));
        var code = $"class C {{ void Outer() {{\n void Inner() {{\n{inner}\n }}\n Inner();\n}} }}";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Equal(2, diags.Count(d => d.Id == DiagnosticDescriptors.MethodLengthId));
    }

    [Fact]
    public async Task StatementPackingOnSingleLineFailsWithSS002()
    {
        const string code = "class C { void M() {\n var a = 1; var b = 2;\n} }";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Contains(diags, d => d.Id == DiagnosticDescriptors.StatementPackingId);
    }

    [Fact]
    public async Task ForLoopHeaderSemicolonsAreAllowed()
    {
        const string code = "class C { void M() {\n for (var i = 0; i < 3; i++)\n {\n var x = i;\n }\n} }";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Empty(diags);
    }

    [Fact]
    public async Task GeneratedFilePathIsExcludedByAllowlist()
    {
        var code = BuildMethodWithBodyLines(15, includeCommentsAndBlanks: false);
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code, "obj/Debug/net10.0/Sample.g.cs");
        Assert.Empty(diags);
    }

    [Fact]
    public async Task InvalidSyntaxFailsClosedWithSS003()
    {
        const string code = "class C { void Broken( { var x = 1; }";
        var diags = await AnalyzerTestHarness.AnalyzeAsync(code);
        Assert.Contains(diags, d => d.Id == DiagnosticDescriptors.SyntaxErrorFailClosedId);
    }

    private static string BuildMethodWithBodyLines(int count, bool includeCommentsAndBlanks)
    {
        var lines = Enumerable.Range(1, count).Select(i => $"var x{i} = {i};").ToList();
        if (includeCommentsAndBlanks)
        {
            lines.Insert(0, "// comment-only line");
            lines.Insert(1, "");
        }
        return $"class C {{\n void M()\n {{\n{string.Join("\n", lines)}\n }}\n}}";
    }
}

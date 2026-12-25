using Xunit;

namespace Janaki.Analyzer.Tests;

public sealed class P00ProofServerComplianceTests
{
    [Theory]
    [InlineData("Models.cs")]
    [InlineData("Program.cs")]
    [InlineData("SyntheticStore.cs")]
    public async Task P00ProofServerSourceFilesSatisfyMethodLengthAndAntiEvasionRules(string fileName)
    {
        var path = Path.Combine(FindRepoRoot(), "proofs", "p00-offline-proof", "Server", fileName);
        var source = await File.ReadAllTextAsync(path);
        var diagnostics = await AnalyzerTestHarness.AnalyzeAsync(source, path);
        Assert.Empty(diagnostics);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "JanakiDental.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}

using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed partial class CoverageGateConfigTests
{
    private static readonly string[] ExpectedModules =
    [
        "Janaki.Modules.Access",
        "Janaki.Modules.Patients",
        "Janaki.Modules.Catalogue",
        "Janaki.Modules.Appointments",
        "Janaki.Modules.Clinical",
        "Janaki.Modules.Billing",
    ];

    [Fact]
    public void CoverageGateTargetsAllSixClosedModules()
    {
        var script = ReadCoverageGateScript();
        var match = TargetPackagesRegex().Match(script);
        Assert.True(match.Success);
        var actualModules = QuotedStringRegex().Matches(match.Groups[1].Value)
            .Select(m => m.Groups[1].Value)
            .ToArray();
        Assert.Equal(ExpectedModules.Order(), actualModules.Order());
    }

    [Fact]
    public void CoverageGateEnforcesAtLeastEightyPercentThreshold()
    {
        var script = ReadCoverageGateScript();
        var match = ThresholdRegex().Match(script);
        Assert.True(match.Success);
        var threshold = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.True(threshold >= 80.0, $"Expected threshold >= 80.0, got {threshold}.");
    }

    private static string ReadCoverageGateScript()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "deploy", "check-coverage-gate.py");
            if (File.Exists(candidate))
            {
                return File.ReadAllText(candidate);
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("Could not locate deploy/check-coverage-gate.py.");
    }

    [GeneratedRegex(@"TARGET_PACKAGES\s*=\s*\(([^)]*)\)", RegexOptions.Singleline)]
    private static partial Regex TargetPackagesRegex();

    [GeneratedRegex(@"[""']([^""']+)[""']")]
    private static partial Regex QuotedStringRegex();

    [GeneratedRegex(@"THRESHOLD\s*=\s*([0-9]+(?:\.[0-9]+)?)")]
    private static partial Regex ThresholdRegex();
}

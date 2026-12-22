using System;

namespace Janaki.Analyzers;

internal static class GeneratedPathFilter
{
    private static readonly string[] ExcludedSuffixes =
    [
        ".g.cs",
        ".g.i.cs",
        ".designer.cs",
        ".generated.cs",
        "assemblyattributes.cs",
        "assemblyinfo.cs"
    ];

    public static bool IsExcluded(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return false;
        var normalized = filePath!.Replace('\\', '/');
        if (normalized.IndexOf("/obj/", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        foreach (var suffix in ExcludedSuffixes)
        {
            if (normalized.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}

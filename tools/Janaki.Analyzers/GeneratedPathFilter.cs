using System;
using Microsoft.CodeAnalysis;

namespace Janaki.Analyzers;

internal static class GeneratedPathFilter
{
    // Restrict exemptions strictly to verified build-output directories (/obj/).
    // Handwritten files in src/ or tests/ cannot bypass SS-STD-001 via filename or fake headers.
    public static bool IsExcluded(SyntaxTree tree)
    {
        var filePath = tree.FilePath;
        if (string.IsNullOrWhiteSpace(filePath)) return false;
        var normalized = filePath.Replace('\\', '/');
        return IsInObjDirectory(normalized);
    }

    private static bool IsInObjDirectory(string normalizedPath) =>
        normalizedPath.StartsWith("obj/", StringComparison.OrdinalIgnoreCase) ||
        normalizedPath.IndexOf("/obj/", StringComparison.OrdinalIgnoreCase) >= 0;
}

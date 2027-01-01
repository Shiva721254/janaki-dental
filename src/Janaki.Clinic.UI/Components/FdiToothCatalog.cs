using Janaki.Contracts;

namespace Janaki.Clinic.UI.Components;

internal static class FdiToothCatalog
{
    internal static readonly int[] AdultUpperRight = [18, 17, 16, 15, 14, 13, 12, 11];
    internal static readonly int[] AdultUpperLeft = [21, 22, 23, 24, 25, 26, 27, 28];
    internal static readonly int[] AdultLowerRight = [48, 47, 46, 45, 44, 43, 42, 41];
    internal static readonly int[] AdultLowerLeft = [31, 32, 33, 34, 35, 36, 37, 38];

    internal static readonly int[] PrimaryUpperRight = [55, 54, 53, 52, 51];
    internal static readonly int[] PrimaryUpperLeft = [61, 62, 63, 64, 65];
    internal static readonly int[] PrimaryLowerRight = [85, 84, 83, 82, 81];
    internal static readonly int[] PrimaryLowerLeft = [71, 72, 73, 74, 75];

    internal static readonly string[] Surfaces = ["M", "O", "D", "B", "L", "I", "Full", "Root"];

    internal static readonly string[] FindingKinds =
    [
        ChartFindingKind.Observed,
        ChartFindingKind.Completed,
        ChartFindingKind.Absent,
        ChartFindingKind.Unknown
    ];

    internal static bool IsPrimary(int tooth) => tooth >= 51 && tooth <= 85;

    internal static string FindingLabel(string kind) => kind switch
    {
        ChartFindingKind.Observed => "Observed",
        ChartFindingKind.Completed => "Completed",
        ChartFindingKind.Absent => "Absent",
        ChartFindingKind.Unknown => "Unknown",
        _ => "Unknown"
    };

    internal static string FindingCssClass(string? kind) => kind switch
    {
        ChartFindingKind.Observed => "finding-observed",
        ChartFindingKind.Completed => "finding-completed",
        ChartFindingKind.Absent => "finding-absent",
        ChartFindingKind.Unknown => "finding-unknown",
        _ => "finding-none"
    };

    internal static string FindingShortCode(string? kind) => kind switch
    {
        ChartFindingKind.Observed => "OBS",
        ChartFindingKind.Completed => "CMP",
        ChartFindingKind.Absent => "ABS",
        ChartFindingKind.Unknown => "UNK",
        _ => ""
    };

    internal static DentalChartEntryDto? LatestActiveEntry(IReadOnlyList<DentalChartEntryDto> entries, int tooth)
    {
        var superseded = entries
            .Where(e => e.CorrectsEntryId.HasValue)
            .Select(e => e.CorrectsEntryId!.Value)
            .ToHashSet();
        return entries
            .Where(e => e.FdiToothNumber == tooth && !superseded.Contains(e.EntryId))
            .OrderByDescending(e => e.RecordedUtc)
            .FirstOrDefault();
    }

    internal static DentalChartEntryDto[] EntriesForTooth(IReadOnlyList<DentalChartEntryDto> entries, int tooth) =>
        entries.Where(e => e.FdiToothNumber == tooth)
            .OrderByDescending(e => e.RecordedUtc)
            .ToArray();
}

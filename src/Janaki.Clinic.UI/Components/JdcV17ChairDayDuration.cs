using System.Globalization;
using Janaki.Contracts;

namespace Janaki.Clinic.UI.Components;

internal static class JdcV17ChairDayDuration
{
    private static readonly TimeSpan KathmanduOffset = TimeSpan.FromMinutes(345);

    internal static string MinutesText(IEnumerable<AppointmentDto> rows, DateOnly day, string status) => rows
        .Where(row => string.Equals(row.Status, status, StringComparison.Ordinal))
        .Sum(row => ClippedMinutes(row, day)).ToString("0.##", CultureInfo.InvariantCulture);

    private static decimal ClippedMinutes(AppointmentDto row, DateOnly day)
    {
        if (!JdcV14ClinicDay.Overlaps(row.StartUtc, row.EndUtc, day)) return 0;
        var first = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), KathmanduOffset);
        var last = first.AddDays(1);
        var start = row.StartUtc > first ? row.StartUtc : first;
        var end = row.EndUtc < last ? row.EndUtc : last;
        return (decimal)(end - start).Ticks / TimeSpan.TicksPerMinute;
    }
}

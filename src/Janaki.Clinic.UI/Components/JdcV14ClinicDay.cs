using System.Globalization;
using Janaki.Contracts;

namespace Janaki.Clinic.UI.Components;

internal static class JdcV14ClinicDay
{
    private static readonly TimeSpan KathmanduOffset = TimeSpan.FromMinutes(345);

    internal static DateOnly Date(DateTimeOffset instant) => DateOnly.FromDateTime(instant.ToOffset(KathmanduOffset).DateTime);

    internal static string Time(DateTimeOffset instant) => instant.ToOffset(KathmanduOffset).ToString("HH:mm", CultureInfo.InvariantCulture);

    internal static bool Overlaps(DateTimeOffset start, DateTimeOffset end, DateOnly day)
    {
        if (day == DateOnly.MinValue || day == DateOnly.MaxValue) return false;
        var first = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), KathmanduOffset);
        return start < first.AddDays(1) && end > first && end > start;
    }

    internal static AppointmentDto[] Rows(IReadOnlyList<AppointmentDto> appointments, DateOnly day) => appointments
        .Where(row => Overlaps(row.StartUtc, row.EndUtc, day))
        .OrderBy(row => row.StartUtc)
        .ThenBy(row => row.ChairNumber)
        .ThenBy(row => row.AppointmentId)
        .ToArray();

    internal static string DisplayTime(DateTimeOffset instant, DateOnly day) => Date(instant) == day
        ? Time(instant)
        : $"{Date(instant).ToString("dd MMM", CultureInfo.InvariantCulture)} {Time(instant)}";

    internal static string PatientLabel(Guid patientId, IReadOnlyList<PatientDetailsDto> scopedPatients) =>
        scopedPatients.FirstOrDefault(patient => patient.PatientId == patientId)?.FullName ?? "Patient details unavailable";

    internal static string StatusLabel(string status) => status switch
    {
        AppointmentStatus.Scheduled => "Scheduled",
        AppointmentStatus.Completed => "Completed",
        AppointmentStatus.Cancelled => "Cancelled",
        AppointmentStatus.NoShow => "No-show",
        _ => "Unknown status"
    };
}

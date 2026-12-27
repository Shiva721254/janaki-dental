using Janaki.Contracts;

namespace Janaki.Clinic.UI.Components;

public enum JdcV16SlotReview
{
    InvalidDraft,
    ActivePatientRequired,
    VisibleConflict,
    NoVisibleConflict
}

public static class JdcV16SlotPreview
{
    private static readonly TimeSpan KathmanduOffset = TimeSpan.FromMinutes(345);

    public static JdcV16SlotReview Review(DateOnly day, int chair, int minute, IReadOnlyList<PatientDetailsDto> patients,
        IReadOnlyList<AppointmentDto> appointments)
    {
        if (day == DateOnly.MinValue || day == DateOnly.MaxValue || chair is < 1 or > 3 || minute is < 540 or > 960 || minute % 30 != 0)
            return JdcV16SlotReview.InvalidDraft;
        if (patients.Count != 1 || !patients[0].IsActive || patients[0].PatientId == Guid.Empty) return JdcV16SlotReview.ActivePatientRequired;
        var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), KathmanduOffset).AddMinutes(minute);
        return appointments.Any(row => VisibleOverlap(row, chair, start, start.AddMinutes(30)))
            ? JdcV16SlotReview.VisibleConflict : JdcV16SlotReview.NoVisibleConflict;
    }

    private static bool VisibleOverlap(AppointmentDto row, int chair, DateTimeOffset start, DateTimeOffset end) =>
        row.ChairNumber == chair && row.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.NoShow) && row.EndUtc > row.StartUtc && row.StartUtc < end && row.EndUtc > start;
}

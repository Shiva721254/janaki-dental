using Janaki.Contracts;

namespace Janaki.Clinic.UI.Components;

public enum JdcV16SlotReview
{
    InvalidDraft,
    ActivePatientRequired,
    VisibleConflict,
    NoVisibleConflict
}

public readonly record struct JdcV16SlotCandidate(int Chair, int Minute);

public static class JdcV16SlotPreview
{
    internal const int MinimumChair = 1;
    internal const int MaximumChair = 3;
    internal const int OpeningMinute = 540;
    internal const int LastStartMinute = 960;
    internal const int SlotMinutes = 30;
    private const int AlternativeLimit = 6;
    private static readonly TimeSpan KathmanduOffset = TimeSpan.FromMinutes(345);

    public static JdcV16SlotReview Review(DateOnly day, int chair, int minute, IReadOnlyList<PatientDetailsDto> patients,
        IReadOnlyList<AppointmentDto> appointments)
    {
        if (day == DateOnly.MinValue || day == DateOnly.MaxValue || chair is < MinimumChair or > MaximumChair
            || minute is < OpeningMinute or > LastStartMinute || minute % SlotMinutes != 0)
            return JdcV16SlotReview.InvalidDraft;
        if (patients.Count != 1 || !patients[0].IsActive || patients[0].PatientId == Guid.Empty) return JdcV16SlotReview.ActivePatientRequired;
        var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), KathmanduOffset).AddMinutes(minute);
        return appointments.Any(row => VisibleOverlap(row, chair, start, start.AddMinutes(SlotMinutes)))
            ? JdcV16SlotReview.VisibleConflict : JdcV16SlotReview.NoVisibleConflict;
    }

    public static JdcV16SlotCandidate[] Alternatives(DateOnly day, int chair, int minute,
        IReadOnlyList<PatientDetailsDto> patients, IReadOnlyList<AppointmentDto> appointments)
    {
        if (Review(day, chair, minute, patients, appointments) is JdcV16SlotReview.InvalidDraft or JdcV16SlotReview.ActivePatientRequired)
            return [];
        return DemoSlots().Where(candidate => candidate != new JdcV16SlotCandidate(chair, minute))
            .Where(candidate => Review(day, candidate.Chair, candidate.Minute, patients, appointments) == JdcV16SlotReview.NoVisibleConflict)
            .OrderBy(candidate => Math.Abs(candidate.Minute - minute))
            .ThenBy(candidate => candidate.Chair != chair)
            .ThenBy(candidate => candidate.Minute)
            .ThenBy(candidate => candidate.Chair)
            .Take(AlternativeLimit).ToArray();
    }

    private static IEnumerable<JdcV16SlotCandidate> DemoSlots() =>
        from index in Enumerable.Range(0, (LastStartMinute - OpeningMinute) / SlotMinutes + 1)
        from chair in Enumerable.Range(MinimumChair, MaximumChair - MinimumChair + 1)
        select new JdcV16SlotCandidate(chair, OpeningMinute + index * SlotMinutes);

    private static bool VisibleOverlap(AppointmentDto row, int chair, DateTimeOffset start, DateTimeOffset end) =>
        row.ChairNumber == chair && row.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.NoShow) && row.EndUtc > row.StartUtc && row.StartUtc < end && row.EndUtc > start;
}

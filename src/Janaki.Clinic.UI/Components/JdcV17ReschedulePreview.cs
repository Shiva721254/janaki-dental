using Janaki.Contracts;

namespace Janaki.Clinic.UI.Components;

public enum JdcV17RescheduleOutcome
{
    IneligibleAppointment,
    InvalidDraft,
    VisibleConflict,
    NoVisibleConflict,
    UnchangedSlot
}

public static class JdcV17ReschedulePreview
{
    public static AppointmentDto[] Eligible(DateOnly day, IReadOnlyList<PatientDetailsDto> patients, IReadOnlyList<AppointmentDto> appointments)
    {
        if (patients.Count != 1 || !patients[0].IsActive || patients[0].PatientId == Guid.Empty) return [];
        return JdcV14ClinicDay.Rows(appointments, day)
            .Where(row => IsEligible(row, patients[0].PatientId, day))
            .Where(row => appointments.Count(item => item.AppointmentId == row.AppointmentId) == 1)
            .ToArray();
    }

    private static bool IsEligible(AppointmentDto row, Guid patientId, DateOnly day) =>
        row.AppointmentId != Guid.Empty && row.PatientId == patientId && row.Status == AppointmentStatus.Scheduled
        && row.RowVersion is > 0 and < long.MaxValue && row.EndUtc - row.StartUtc == TimeSpan.FromMinutes(30)
        && JdcV14ClinicDay.Date(row.StartUtc) == day;

    public static JdcV17RescheduleOutcome Review(DateOnly day, int chair, int minute, Guid appointmentId,
        IReadOnlyList<PatientDetailsDto> patients, IReadOnlyList<AppointmentDto> appointments)
    {
        var original = Eligible(day, patients, appointments).FirstOrDefault(row => row.AppointmentId == appointmentId);
        if (original is null) return JdcV17RescheduleOutcome.IneligibleAppointment;
        var review = JdcV16SlotPreview.Review(day, chair, minute, patients, OtherRows(original, appointments));
        return MapReview(review, original, chair, minute);
    }

    public static JdcV16SlotCandidate[] Alternatives(DateOnly day, int chair, int minute, Guid appointmentId,
        IReadOnlyList<PatientDetailsDto> patients, IReadOnlyList<AppointmentDto> appointments)
    {
        var original = Eligible(day, patients, appointments).FirstOrDefault(row => row.AppointmentId == appointmentId);
        if (original is null) return [];
        return JdcV16SlotPreview.Alternatives(day, chair, minute, patients, OtherRows(original, appointments))
            .Where(candidate => !IsSameSlot(original, candidate.Chair, candidate.Minute))
            .ToArray();
    }

    private static AppointmentDto[] OtherRows(AppointmentDto original, IReadOnlyList<AppointmentDto> appointments) =>
        appointments.Where(row => row.AppointmentId != original.AppointmentId).ToArray();

    private static JdcV17RescheduleOutcome MapReview(JdcV16SlotReview review, AppointmentDto original, int chair, int minute) => review switch
    {
        JdcV16SlotReview.VisibleConflict => JdcV17RescheduleOutcome.VisibleConflict,
        JdcV16SlotReview.NoVisibleConflict when IsSameSlot(original, chair, minute) => JdcV17RescheduleOutcome.UnchangedSlot,
        JdcV16SlotReview.NoVisibleConflict => JdcV17RescheduleOutcome.NoVisibleConflict,
        _ => JdcV17RescheduleOutcome.InvalidDraft
    };

    internal static bool IsSameSlot(AppointmentDto original, int chair, int minute) =>
        original.ChairNumber == chair && original.StartUtc.ToOffset(TimeSpan.FromMinutes(345)).TimeOfDay == TimeSpan.FromMinutes(minute);
}

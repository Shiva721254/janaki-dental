using Janaki.Contracts;

namespace Janaki.Clinic.UI.Components;

public enum JdcV18LifecycleOutcome
{
    IneligibleAppointment,
    InvalidScenario,
    TooEarly,
    ReviewOnly
}

public static class JdcV18LifecyclePreview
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
        && row.RowVersion is > 0 and < long.MaxValue && JdcV14ClinicDay.Date(row.StartUtc) == day;

    public static JdcV18LifecycleOutcome Review(DateOnly day, Guid appointmentId, string target, string scenario,
        IReadOnlyList<PatientDetailsDto> patients, IReadOnlyList<AppointmentDto> appointments)
    {
        if (!Eligible(day, patients, appointments).Any(row => row.AppointmentId == appointmentId))
            return JdcV18LifecycleOutcome.IneligibleAppointment;
        if (target is not (AppointmentStatus.Cancelled or AppointmentStatus.Completed or AppointmentStatus.NoShow)
            || scenario is not ("before" or "at-start")) return JdcV18LifecycleOutcome.InvalidScenario;
        return scenario == "before" && target is (AppointmentStatus.Completed or AppointmentStatus.NoShow)
            ? JdcV18LifecycleOutcome.TooEarly : JdcV18LifecycleOutcome.ReviewOnly;
    }
}

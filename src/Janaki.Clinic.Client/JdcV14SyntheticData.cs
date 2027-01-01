using Janaki.Contracts;

namespace Janaki.Clinic.Client;

internal static class JdcV14SyntheticData
{
    internal static readonly DateOnly FirstDay = new(2026, 12, 27);
    internal static readonly DateOnly SecondDay = FirstDay.AddDays(1);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private static readonly Guid FirstId = new("00000000-0000-4000-8000-000000000001");
    private static readonly Guid SecondId = new("00000000-0000-4000-8000-000000000002");
    private static readonly Guid RestrictedId = new("00000000-0000-4000-8000-000000000003");

    internal static IReadOnlyList<PatientDetailsDto> Patients { get; } =
    [
        MakePatient(FirstId, "DEMO-001", "Synthetic Patient A", true),
        MakePatient(SecondId, "DEMO-002", "Synthetic Patient B", false)
    ];

    internal static IReadOnlyList<AppointmentDto> Appointments { get; } =
    [
        MakeAppointment(FirstId, 1, Start, AppointmentStatus.Scheduled),
        MakeAppointment(RestrictedId, 2, Start.AddHours(1), AppointmentStatus.Cancelled),
        MakeAppointment(SecondId, 1, Start.AddHours(2), AppointmentStatus.Completed),
        MakeAppointment(FirstId, 3, Start.AddDays(1), AppointmentStatus.Scheduled)
    ];

    private static PatientDetailsDto MakePatient(Guid id, string number, string name, bool active) =>
        new(id, number, name, null, null, string.Empty, active, 1, Start, Start);

    private static AppointmentDto MakeAppointment(Guid patientId, int chair, DateTimeOffset start, string status) =>
        new(Guid.NewGuid(), patientId, Guid.Empty, null, chair, start, start.AddMinutes(30), status, 1);
}

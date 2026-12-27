namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public sealed class FixtureMobileReadModel : IMobileReadModel
{
    private static readonly MobilePatient[] Patients =
    [
        new("JD-1001", "Demo Patient A", PatientStatus.Active),
        new("JD-1002", "Demo Patient B", PatientStatus.Active),
        new("JD-1003", "Demo Patient C", PatientStatus.Active),
        new("JD-1004", "Demo Patient D", PatientStatus.Inactive)
    ];

    private static readonly MobileTreatment[] Treatments =
    [
        new("Consultation", 30, 500m),
        new("Cleaning", 45, 1500m),
        new("Filling", 45, 2000m),
        new("Follow-up", 20, 300m)
    ];

    private static readonly MobileAppointment[] Appointments =
    [
        Appointment(27, 8, 30, 1, 0, 0, AppointmentStatus.Booked),
        Appointment(27, 9, 15, 2, 1, 1, AppointmentStatus.Booked),
        Appointment(27, 10, 30, 1, 2, 2, AppointmentStatus.Cancelled),
        Appointment(27, 13, 0, 2, 3, 3, AppointmentStatus.Booked),
        Appointment(28, 8, 30, 1, 1, 0, AppointmentStatus.Booked),
        Appointment(30, 11, 0, 2, 0, 3, AppointmentStatus.Booked)
    ];

    private static MobileAppointment Appointment(int day, int hour, int minute,
        int chair, int patient, int treatment, AppointmentStatus status) =>
        new(new DateOnly(2026, 12, day), new TimeOnly(hour, minute),
            chair, Patients[patient], Treatments[treatment], status);

    public IReadOnlyList<MobileAppointment> Agenda(DateOnly day, AppointmentStatus status) =>
        Appointments.Where(entry => entry.Day == day &&
            (status == AppointmentStatus.All || entry.Status == status)).OrderBy(entry => entry.Start).ToArray();

    public IReadOnlyList<MobilePatient> FindPatients(string query, PatientStatus status) =>
        Patients.Where(patient => (status == PatientStatus.All || patient.Status == status) &&
            MatchesPatient(patient, query.Trim())).ToArray();

    public IReadOnlyList<MobileTreatment> FindTreatments(string query) =>
        Treatments.Where(treatment => treatment.Name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();

    private static bool MatchesPatient(MobilePatient patient, string query) =>
        patient.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        patient.Id.Contains(query, StringComparison.OrdinalIgnoreCase);
}

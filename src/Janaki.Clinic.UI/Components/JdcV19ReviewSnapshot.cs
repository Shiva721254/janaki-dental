using Janaki.Contracts;

namespace Janaki.Clinic.UI.Components;

internal sealed class JdcV19ReviewSnapshot
{
    private (DateOnly Day, IReadOnlyList<PatientDetailsDto> Patients, IReadOnlyList<AppointmentDto> Appointments,
        PatientDetailsDto Patient, AppointmentDto[] Rows)? previous;

    public bool RequiresReset(DateOnly day, IReadOnlyList<PatientDetailsDto> patients, IReadOnlyList<AppointmentDto> appointments)
    {
        if (patients.Count != 1 || !patients[0].IsActive)
        {
            previous = null;
            return true;
        }
        if (Matches(day, patients, appointments)) return false;
        previous = (day, patients, appointments, patients[0], appointments.ToArray());
        return true;
    }

    public bool Matches(DateOnly day, IReadOnlyList<PatientDetailsDto> patients, IReadOnlyList<AppointmentDto> appointments) =>
        patients.Count == 1 && patients[0].IsActive && previous is { } snapshot && snapshot.Day == day
        && ReferenceEquals(snapshot.Patients, patients) && ReferenceEquals(snapshot.Appointments, appointments)
        && ReferenceEquals(snapshot.Patient, patients[0]) && snapshot.Rows.SequenceEqual(appointments);
}

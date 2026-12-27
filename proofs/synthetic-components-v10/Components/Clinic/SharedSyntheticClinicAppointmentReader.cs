using System;
using System.Collections.Generic;
using System.Linq;
using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

/// <summary>Read-only projection of the isolated fixture agenda; no real module bridge.</summary>
public sealed class SharedSyntheticClinicAppointmentReader(IAppointmentAgendaReader agenda) : ISyntheticClinicAppointmentReader
{
    public IReadOnlyList<SyntheticClinicAppointmentSummary> FindForPatient(string clinicNumber)
    {
        return Array.AsReadOnly(Enumerable.Range(0, AppointmentFixture.DemoDayCount)
            .SelectMany(offset => agenda.GetDay(AppointmentFixture.DemoDay.AddDays(offset)))
            .Where(item => item.PatientId == clinicNumber && Enum.IsDefined(item.Status))
            .Select(Project).ToArray());
    }

    private static SyntheticClinicAppointmentSummary Project(Appointment item) =>
        new(item.Id, item.PatientId, item.Day, item.Start, ToClinicStatus(item.Status));

    private static SyntheticClinicAppointmentStatus ToClinicStatus(AppointmentStatus status) => status switch
    {
        AppointmentStatus.Scheduled => SyntheticClinicAppointmentStatus.Scheduled,
        AppointmentStatus.CheckedIn => SyntheticClinicAppointmentStatus.CheckedIn,
        AppointmentStatus.Completed => SyntheticClinicAppointmentStatus.Completed,
        AppointmentStatus.Cancelled => SyntheticClinicAppointmentStatus.Cancelled,
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };
}

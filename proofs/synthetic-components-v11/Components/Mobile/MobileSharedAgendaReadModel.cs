using Janaki.Proofs.SyntheticComponents.Appointments;
using SharedAppointment = Janaki.Proofs.SyntheticComponents.Appointments.Appointment;
using SharedStatus = Janaki.Proofs.SyntheticComponents.Appointments.AppointmentStatus;

namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public enum MobileSharedAgendaStatus { All, Scheduled, CheckedIn, Completed, Cancelled }
public enum MobileSharedChairFilter { All = 0, Chair1 = 1, Chair2 = 2 }

public sealed record MobileSharedAppointment(string Id, DateOnly Day, TimeOnly Start, TimeOnly End, int Chair,
    string PatientId, string PatientName, string TreatmentId, MobileSharedAgendaStatus Status);

public sealed record MobileSharedAgendaView(int Total, IReadOnlyList<MobileSharedAppointment> Rows)
{
    public static MobileSharedAgendaView Empty { get; } = new(0, []);
    public MobileDailyAgendaDashboard Dashboard { get; init; } = MobileDailyAgendaDashboard.Empty;
}

public interface IMobileSharedAgendaReadModel
{
    IReadOnlyList<MobileSharedAppointment> GetDay(DateOnly day);
}

/// <summary>Read-only projection of the same isolated appointment lab, never a network or clinical service.</summary>
public sealed class MobileSharedAgendaReadModel(IAppointmentAgendaReader agenda, IMobileReadModel directory)
    : IMobileSharedAgendaReadModel
{
    public IReadOnlyList<MobileSharedAppointment> GetDay(DateOnly day) =>
        agenda.GetDay(day).Where(item => item.Day == day).Select(Project).OfType<MobileSharedAppointment>()
            .OrderBy(item => item.Start).ThenBy(item => item.Id, StringComparer.Ordinal).ToArray();

    private MobileSharedAppointment? Project(SharedAppointment item)
    {
        var matches = directory.FindPatients(item.PatientId, PatientStatus.All).Where(candidate => candidate.Id == item.PatientId).Take(2).ToArray();
        var patient = matches.Length == 1 ? matches[0] : null;
        var status = MapStatus(item.Status);
        return patient is null || status is null ? null : new(item.Id, item.Day, item.Start, item.End, item.Chair,
            patient.Id, patient.Name, item.TreatmentId, status.Value);
    }

    private static MobileSharedAgendaStatus? MapStatus(SharedStatus status) => status switch
    {
        SharedStatus.Scheduled => MobileSharedAgendaStatus.Scheduled,
        SharedStatus.CheckedIn => MobileSharedAgendaStatus.CheckedIn,
        SharedStatus.Completed => MobileSharedAgendaStatus.Completed,
        SharedStatus.Cancelled => MobileSharedAgendaStatus.Cancelled,
        _ => null
    };
}

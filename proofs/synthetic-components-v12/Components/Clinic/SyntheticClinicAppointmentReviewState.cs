namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

public enum ClinicAppointmentFilter { All, Scheduled, CheckedIn, Completed, Cancelled, Unavailable }

/// <summary>Component-local inspection of scoped fictional appointments only.</summary>
public sealed class SyntheticClinicAppointmentReviewState
{
    public ClinicAppointmentFilter Filter { get; private set; }
    public SyntheticClinicAppointmentSummary? Selected { get; private set; }

    public IReadOnlyList<SyntheticClinicAppointmentSummary> Visible(ISyntheticPatientService patients,
        ClinicDemoRole role, string clinicNumber)
        => Array.AsReadOnly(patients.GetAppointments(role, clinicNumber)
            .GroupBy(item => item.AppointmentId, StringComparer.Ordinal)
            .Where(group => group.Count() == 1).Select(group => group.Single())
            .Where(item => Matches(item.Status))
            .OrderBy(item => item.Day).ThenBy(item => item.Start)
            .ThenBy(item => item.AppointmentId, StringComparer.Ordinal).ToArray());

    public void ChangeFilter(ClinicAppointmentFilter filter)
    {
        Filter = Enum.IsDefined(filter) ? filter : ClinicAppointmentFilter.Unavailable;
        Close();
    }

    public bool Open(ISyntheticPatientService patients, ClinicDemoRole role, string clinicNumber, string appointmentId)
    {
        Close();
        var candidate = Find(patients, role, clinicNumber, appointmentId);
        if (candidate is not { CanReview: true })
            return false;
        Selected = candidate;
        return true;
    }

    public SyntheticClinicAppointmentSummary? Current(ISyntheticPatientService patients, ClinicDemoRole role, string clinicNumber)
    {
        if (Selected is not null && Selected == Find(patients, role, clinicNumber, Selected.AppointmentId))
            return Selected;
        Close();
        return null;
    }

    public void Close() => Selected = null;

    public void Reset() => ChangeFilter(ClinicAppointmentFilter.All);

    private SyntheticClinicAppointmentSummary? Find(ISyntheticPatientService patients, ClinicDemoRole role,
        string clinicNumber, string appointmentId)
        => Visible(patients, role, clinicNumber)
            .SingleOrDefault(item => item.AppointmentId == appointmentId && item.CanReview);

    private bool Matches(SyntheticClinicAppointmentStatus status) => Filter switch
    {
        ClinicAppointmentFilter.All => Enum.IsDefined(status),
        ClinicAppointmentFilter.Scheduled => status == SyntheticClinicAppointmentStatus.Scheduled,
        ClinicAppointmentFilter.CheckedIn => status == SyntheticClinicAppointmentStatus.CheckedIn,
        ClinicAppointmentFilter.Completed => status == SyntheticClinicAppointmentStatus.Completed,
        ClinicAppointmentFilter.Cancelled => status == SyntheticClinicAppointmentStatus.Cancelled,
        _ => false
    };
}

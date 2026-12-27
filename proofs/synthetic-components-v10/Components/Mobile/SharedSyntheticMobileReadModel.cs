using System.Text.RegularExpressions;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;

namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

/// <summary>Projects the isolated clinic demo repository into a read-only mobile directory.</summary>
public sealed class SharedSyntheticMobileReadModel(ISyntheticPatientRepository repository) : IMobileReadModel
{
    private readonly FixtureMobileReadModel _fixtures = new();

    public IReadOnlyList<MobilePatient> FindPatients(string query, PatientStatus status)
    {
        var term = Regex.Replace(query.Trim(), @"\s+", " ");
        return repository.Snapshot().Select(Project)
            .Where(patient => PatientsMatch(patient, term, status))
            .Take(50)
            .ToArray();
    }

    public IReadOnlyList<MobileTreatment> FindTreatments(string query) => _fixtures.FindTreatments(query);

    public IReadOnlyList<MobileAppointment> Agenda(DateOnly day, AppointmentStatus status)
    {
        var patients = repository.Snapshot().Select(Project).ToArray();
        return _fixtures.Agenda(day, status)
            .Join(patients, item => item.Patient.Id, patient => patient.Id, ProjectAgenda)
            .OrderBy(item => item.Start)
            .ToArray();
    }

    private static MobilePatient Project(SyntheticPatient patient) => new(
        patient.ClinicNumber, patient.Name, patient.Active ? PatientStatus.Active : PatientStatus.Inactive);

    private static MobileAppointment ProjectAgenda(MobileAppointment appointment, MobilePatient patient)
        => appointment with { Patient = patient };

    private static bool PatientsMatch(MobilePatient patient, string term, PatientStatus status)
        => (status == PatientStatus.All || patient.Status == status)
            && (patient.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || patient.Id.Equals(term, StringComparison.OrdinalIgnoreCase));
}
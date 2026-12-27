using Janaki.Proofs.SyntheticComponents.Components.Clinic;

namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

internal static class SharedMobileChecks
{
    public static int Run() => CheckRegistration() + CheckRoleAndDuplicates()
        + CheckPreviewIsolation() + CheckAgendaProjection();

    private static int CheckRegistration()
    {
        var repository = new InMemorySyntheticPatientRepository();
        var clinic = new SyntheticPatientService(repository);
        var mobile = new SharedSyntheticMobileReadModel(repository);
        var outcome = clinic.ConfirmRegistration(ClinicDemoRole.Receptionist, Draft());
        var found = mobile.FindPatients(" jd-1005 ", PatientStatus.Active).SingleOrDefault();
        return Check(outcome.Succeeded && found?.Id == outcome.Patient?.ClinicNumber, "shared registration ID")
            + Check(found?.Name == "Demo Patient E", "shared registration name")
            + Check(mobile.FindPatients("demo   patient E", PatientStatus.All).Count == 1, "normalized name")
            + Check(mobile.FindPatients("JD-1005", PatientStatus.Inactive).Count == 0, "status mismatch");
    }

    private static int CheckRoleAndDuplicates()
    {
        var repository = new InMemorySyntheticPatientRepository();
        var clinic = new SyntheticPatientService(repository);
        var mobile = new SharedSyntheticMobileReadModel(repository);
        var denied = clinic.ConfirmRegistration(ClinicDemoRole.Dentist, Draft());
        var accepted = clinic.ConfirmRegistration(ClinicDemoRole.Receptionist, Draft());
        var duplicate = clinic.ConfirmRegistration(ClinicDemoRole.Receptionist, Draft());
        return Check(!denied.Succeeded && accepted.Succeeded && !duplicate.Succeeded, "role and duplicate checks")
            + Check(mobile.FindPatients("JD-1005", PatientStatus.All).Count == 1, "duplicate did not mutate snapshot")
            + Check(mobile.FindPatients("DEMO-1005", PatientStatus.All).Count == 0, "no token search in mobile");
    }

    private static int CheckPreviewIsolation()
    {
        var repository = new InMemorySyntheticPatientRepository();
        var clinic = new SyntheticPatientService(repository);
        var mobile = new SharedSyntheticMobileReadModel(repository);
        var separate = new SharedSyntheticMobileReadModel(new InMemorySyntheticPatientRepository());
        var preview = clinic.ReviewRegistration(ClinicDemoRole.Receptionist, Draft());
        var count = Check(preview == RegistrationIssue.None && mobile.FindPatients("JD-1005", PatientStatus.All).Count == 0, "preview does not mutate");
        var confirmed = clinic.ConfirmRegistration(ClinicDemoRole.Receptionist, Draft());
        return count + Check(confirmed.Succeeded && separate.FindPatients("JD-1005", PatientStatus.All).Count == 0, "separate session isolation")
            + Check(mobile.FindPatients("", PatientStatus.All).Count == 5, "one shared record added");
    }

    private static int CheckAgendaProjection()
    {
        var mobile = new SharedSyntheticMobileReadModel(new FixtureSnapshot());
        var entries = mobile.Agenda(MobileWorkspaceState.DemoDay, AppointmentStatus.All);
        return Check(entries.Count == 1, "agenda excludes records without a shared patient")
            + Check(entries.Single().Patient.Name == "Demo Patient Z", "agenda uses snapshot name")
            + Check(entries.Single().Patient.Status == PatientStatus.Inactive, "agenda uses snapshot status")
            + Check(mobile.FindPatients("JD-1001", PatientStatus.Inactive).Count == 1, "directory uses snapshot status");
    }

    private static SyntheticRegistrationDraft Draft() => new("Demo Patient E", "DEMO-1005");

    private static int Check(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException($"Shared mobile synthetic check failed: {description}");
        return 1;
    }

    private sealed class FixtureSnapshot : ISyntheticPatientRepository
    {
        public IReadOnlyList<SyntheticPatient> Snapshot() => [new("JD-1001", "Demo Patient Z", "DEMO-1001", false, false)];
        public SyntheticPatient? TryAdd(SyntheticRegistrationDraft draft) => throw new NotSupportedException("Read-only test fixture.");
    }
}
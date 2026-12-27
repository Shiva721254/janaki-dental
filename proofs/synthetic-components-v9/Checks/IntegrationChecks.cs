using Janaki.Proofs.SyntheticComponents.Appointments;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;
using Janaki.Proofs.SyntheticComponents.Components.Mobile;

internal static class IntegrationChecks
{
    public static int Run()
    {
        var repository = new InMemorySyntheticPatientRepository();
        var clinic = new SyntheticPatientService(repository);
        var mobile = new SharedSyntheticMobileReadModel(repository);
        var directory = new SharedSyntheticAppointmentPatientDirectory(repository);
        var appointments = new AppointmentService(new InMemoryAppointmentRepository(), directory);
        return CheckBefore(clinic, mobile, directory) + CheckAfter(clinic, mobile, directory, appointments);
    }

    private static int CheckBefore(SyntheticPatientService clinic, SharedSyntheticMobileReadModel mobile, SharedSyntheticAppointmentPatientDirectory directory)
    {
        var draft = new SyntheticRegistrationDraft("Demo Patient E", "DEMO-1005");
        return Require(clinic.ReviewRegistration(ClinicDemoRole.Receptionist, draft) == RegistrationIssue.None)
            + Require(mobile.FindPatients("JD-1005", PatientStatus.All).Count == 0)
            + Require(!directory.Snapshot().Any(patient => patient.Id == "JD-1005"));
    }

    private static int CheckAfter(SyntheticPatientService clinic, SharedSyntheticMobileReadModel mobile,
        SharedSyntheticAppointmentPatientDirectory directory, IAppointmentService appointments)
    {
        var outcome = clinic.ConfirmRegistration(ClinicDemoRole.Receptionist, new("Demo Patient E", "DEMO-1005"));
        var patient = mobile.FindPatients("JD-1005", PatientStatus.Active).Single();
        return Require(outcome.Succeeded && outcome.Patient?.ClinicNumber == patient.Id)
            + Require(directory.Snapshot().Single(entry => entry.Id == patient.Id).Name == patient.Name)
            + Require(mobile.FindPatients("DEMO-1005", PatientStatus.All).Count == 0)
            + Require(clinic.GetProfile(ClinicDemoRole.Dentist, patient.Id) is null)
            + CheckWaiting(directory, appointments, patient.Id)
            + CheckAppointment(appointments, patient.Id);
    }


    private static int CheckWaiting(SharedSyntheticAppointmentPatientDirectory directory, IAppointmentService appointments, string patientId)
    {
        var waiting = new WaitingListService(new InMemoryWaitingListRepository(), directory);
        var day = AppointmentFixture.DemoDay;
        var initial = appointments.GetHistory().Count;
        return Require(waiting.Add(day, patientId, "T01") == WaitingListResult.Added)
            + Require(waiting.GetDay(day).Single().PatientId == patientId)
            + Require(appointments.GetHistory().Count == initial)
            + Require(!appointments.GetDay(day).Any(item => item.PatientId == patientId));
    }
    private static int CheckAppointment(IAppointmentService appointments, string patientId)
    {
        var draft = new AppointmentDraft(AppointmentFixture.DemoDay, new TimeOnly(15, 0), 30, patientId, "T01", 1);
        var result = appointments.Schedule("LAB-99", draft);
        return Require(result.IsSuccess && result.Value?.PatientId == patientId)
            + Require(appointments.GetHistory()[0].Current.PatientId == patientId);
    }

    private static int Require(bool condition) => condition ? 1 : throw new InvalidOperationException("Cross-workspace synthetic contract failed.");
}

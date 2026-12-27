using Janaki.Proofs.SyntheticComponents.Appointments;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;
using Janaki.Proofs.SyntheticComponents.Components.Mobile;
using SharedAppointmentStatus = Janaki.Proofs.SyntheticComponents.Appointments.AppointmentStatus;

internal static class ConnectedWorkflowChecks
{
    public static int Run()
    {
        var repository = new InMemorySyntheticPatientRepository();
        var directory = new SharedSyntheticAppointmentPatientDirectory(repository);
        var appointments = new AppointmentService(new InMemoryAppointmentRepository(), directory);
        var clinic = new SyntheticPatientService(repository, new SharedSyntheticClinicAppointmentReader(appointments));
        var mobile = new MobileSharedAgendaReadModel(appointments, new SharedSyntheticMobileReadModel(repository));
        return CheckRegisteredPatient(clinic, mobile, appointments) + CheckAssignedVisit(clinic, mobile, appointments)
            + CheckReset(clinic, mobile, appointments);
    }

    private static int CheckRegisteredPatient(SyntheticPatientService clinic, MobileSharedAgendaReadModel mobile, AppointmentService appointments)
    {
        var outcome = clinic.ConfirmRegistration(ClinicDemoRole.Receptionist, new("Demo Patient E", "DEMO-1005"));
        var row = appointments.ScheduleNext(new AppointmentDraft(AppointmentFixture.DemoDay, new TimeOnly(15, 0), 30, "JD-1005", "T01", 1));
        var projected = mobile.GetDay(AppointmentFixture.DemoDay).Single(item => item.Id == "LAB-05");
        return Require(outcome.Succeeded && row.IsSuccess && row.Value?.Id == projected.Id)
            + Require(projected.PatientName == "Demo Patient E" && projected.PatientId == "JD-1005")
            + Require(projected.Status == MobileSharedAgendaStatus.Scheduled)
            + Require(clinic.GetAppointments(ClinicDemoRole.Dentist, "JD-1005").Count == 0);
    }

    private static int CheckAssignedVisit(SyntheticPatientService clinic, MobileSharedAgendaReadModel mobile, AppointmentService appointments)
    {
        var row = appointments.ScheduleNext(new AppointmentDraft(AppointmentFixture.DemoDay, new TimeOnly(16, 0), 30, "JD-1001", "T01", 1));
        var before = clinic.GetAppointmentReview(ClinicDemoRole.Dentist, "JD-1001", "LAB-06");
        var changed = appointments.ChangeStatus("LAB-06", SharedAppointmentStatus.CheckedIn);
        return Require(row.IsSuccess && before is null && changed.IsSuccess)
            + Require(clinic.GetAppointmentReview(ClinicDemoRole.Dentist, "JD-1001", "LAB-06")?.Status == SyntheticClinicAppointmentStatus.CheckedIn)
            + Require(clinic.GetAppointmentReview(ClinicDemoRole.Receptionist, "JD-1001", "LAB-06") is null)
            + Require(mobile.GetDay(AppointmentFixture.DemoDay).Single(item => item.Id == "LAB-06").Status == MobileSharedAgendaStatus.CheckedIn);
    }

    private static int CheckReset(SyntheticPatientService clinic, MobileSharedAgendaReadModel mobile, AppointmentService appointments)
    {
        appointments.Reset();
        return Require(mobile.GetDay(AppointmentFixture.DemoDay).Count == 4)
            + Require(clinic.GetAppointmentReview(ClinicDemoRole.Dentist, "JD-1001", "LAB-06") is null)
            + Require(clinic.GetProfile(ClinicDemoRole.Receptionist, "JD-1005") is not null)
            + Require(appointments.GetHistory().Count == 4);
    }

    private static int Require(bool condition) => condition ? 1 : throw new InvalidOperationException("Connected synthetic workflow contract failed.");
}

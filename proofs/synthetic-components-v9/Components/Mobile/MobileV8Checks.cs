using Janaki.Proofs.SyntheticComponents.Appointments;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;
using SharedAppointment = Janaki.Proofs.SyntheticComponents.Appointments.Appointment;
using SharedStatus = Janaki.Proofs.SyntheticComponents.Appointments.AppointmentStatus;

namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

internal static class MobileV8Checks
{
    private static DateOnly Day => MobileWorkspaceState.DemoDay;

    public static int Run() => CheckSeed() + CheckLiveSyntheticChanges() + CheckProjectionBoundaries()
        + CheckFiltering() + CheckAccess() + CheckNavigation() + CheckModeReset() + CheckProfileDismissal() + CheckProfileFilter();

    private static int CheckSeed()
    {
        var model = NewSharedModel(new AppointmentService(new InMemoryAppointmentRepository()));
        var rows = model.GetDay(Day);
        return Check(rows.Count == 4, "four shared seed appointments")
            + Check(rows[0].Id == "LAB-01" && rows[0].PatientId == "JD-1001" && rows[0].PatientName == "Demo Patient A", "exact shared identity")
            + Check(rows[0].Status == MobileSharedAgendaStatus.Completed && rows[0].End == new TimeOnly(9, 30), "completed seed and duration")
            + Check(rows[2].Status == MobileSharedAgendaStatus.CheckedIn, "checked-in seed preserved")
            + Check(model.GetDay(Day.AddDays(1)).Count == 0, "empty next demo day");
    }

    private static int CheckLiveSyntheticChanges()
    {
        var repository = new InMemorySyntheticPatientRepository();
        var clinic = new SyntheticPatientService(repository);
        var service = new AppointmentService(new InMemoryAppointmentRepository(), new SharedSyntheticAppointmentPatientDirectory(repository));
        var directory = new SharedSyntheticMobileReadModel(repository);
        var model = new MobileSharedAgendaReadModel(service, directory);
        var registered = clinic.ConfirmRegistration(ClinicDemoRole.Receptionist, new("Demo Patient E", "DEMO-1005"));
        return Check(registered.Succeeded, "fictional registration only") + CheckBooking(service, model, directory);
    }

    private static int CheckBooking(AppointmentService service, MobileSharedAgendaReadModel model, SharedSyntheticMobileReadModel directory)
    {
        var draft = new AppointmentDraft(Day, new TimeOnly(15, 0), 30, "JD-1005", "T01", 1);
        var result = service.Schedule("LAB-05", draft);
        var row = model.GetDay(Day).Single(item => item.Id == "LAB-05");
        return Check(result.IsSuccess && row.PatientId == "JD-1005" && row.PatientName == "Demo Patient E", "shared booking links newly registered exact identity")
            + Check(row.Status == MobileSharedAgendaStatus.Scheduled && row.Start == draft.Start, "scheduled state and slot")
            + Check(directory.Agenda(Day, AppointmentStatus.All).Count == 4, "independent fixture agenda stays unchanged")
            + CheckChanges(service, model);
    }

    private static int CheckChanges(AppointmentService service, MobileSharedAgendaReadModel model)
    {
        var initial = service.GetHistory().Count;
        var count = Check(service.ChangeStatus("LAB-05", SharedStatus.CheckedIn).IsSuccess && Status(model, "LAB-05") == MobileSharedAgendaStatus.CheckedIn, "same session check-in reflected");
        count += Check(service.ChangeStatus("LAB-05", SharedStatus.Completed).IsSuccess && Status(model, "LAB-05") == MobileSharedAgendaStatus.Completed, "same session completion reflected");
        count += Check(service.ChangeStatus("LAB-02", SharedStatus.Cancelled).IsSuccess && Status(model, "LAB-02") == MobileSharedAgendaStatus.Cancelled, "same session cancellation reflected");
        return count + Check(service.GetHistory().Count == initial + 3, "read-only projection never adds history");
    }

    private static MobileSharedAgendaStatus Status(MobileSharedAgendaReadModel model, string id) =>
        model.GetDay(Day).Single(item => item.Id == id).Status;

    private static MobileSharedAgendaReadModel NewSharedModel(IAppointmentAgendaReader reader) => new(reader, new FixtureMobileReadModel());

    private static int CheckProjectionBoundaries()
    {
        var good = AppointmentFixture.CreateSeed()[0];
        var invalidRows = new SharedAppointment[] { good, good with { Id = "LAB-90", PatientId = "JD-9999" },
            good with { Id = "LAB-91", Day = Day.AddDays(1) }, good with { Id = "LAB-92", Status = (SharedStatus)99 } };
        var model = NewSharedModel(new FixedReader(invalidRows));
        return Check(model.GetDay(Day).Count == 1, "missing patient, wrong day and invalid status excluded")
            + Check(model.GetDay(Day).Single().Id == good.Id, "exact matched row only");
    }

    private static int CheckFiltering()
    {
        var state = new MobileWorkspaceState();
        var model = NewSharedModel(new AppointmentService(new InMemoryAppointmentRepository()));
        state.SetSharedAgendaFilter(MobileSharedAgendaStatus.Scheduled);
        var view = state.SharedAgenda(model);
        var count = Check(view.Total == 4 && view.Rows.Count == 2 && view.Rows.All(item => item.Status == MobileSharedAgendaStatus.Scheduled), "status filtering and unfiltered count");
        state.SetSharedAgendaFilter((MobileSharedAgendaStatus)99);
        return count + Check(state.SharedAgendaFilter == MobileSharedAgendaStatus.Scheduled, "invalid filter ignored")
            + Check(state.AgendaFilter == AppointmentStatus.All, "fixture agenda filter independent");
    }

    private static int CheckAccess()
    {
        var state = new MobileWorkspaceState();
        var reader = new FixedReader(AppointmentFixture.CreateSeed());
        var model = NewSharedModel(reader);
        state.SetAccess(MobileAccess.DirectoryCatalogue);
        var count = Check(state.SharedAgenda(model).Rows.Count == 0 && reader.Reads == 0, "directory-only scope does not read shared appointments");
        state.SetAccess(MobileAccess.ScheduleOnly);
        count += Check(state.SharedAgenda(model).Rows.Count == 4 && reader.Reads == 1, "schedule-only can see existing agenda fields");
        state.SetAccess(MobileAccess.None);
        return count + Check(state.SharedAgenda(model).Rows.Count == 0 && reader.Reads == 1, "no access invokes no agenda reader");
    }

    private static int CheckNavigation()
    {
        var state = new MobileWorkspaceState();
        state.SetSharedAgendaFilter(MobileSharedAgendaStatus.Completed);
        state.SelectDay(Day.AddDays(1));
        var count = Check(state.SharedAgendaFilter == MobileSharedAgendaStatus.All, "day change clears shared filter");
        state.SetSharedAgendaFilter(MobileSharedAgendaStatus.CheckedIn);
        state.Select(MobileSection.Patients);
        state.SetSharedAgendaFilter(MobileSharedAgendaStatus.Completed);
        state.Select(MobileSection.Schedule);
        return count + Check(state.SharedAgendaFilter == MobileSharedAgendaStatus.All, "navigation and blocked filter action clear state");
    }

    private static int CheckModeReset()
    {
        var state = new MobileWorkspaceState();
        var reader = new FixedReader(AppointmentFixture.CreateSeed());
        var model = NewSharedModel(reader);
        state.SetSharedAgendaFilter(MobileSharedAgendaStatus.Completed);
        state.SetMode(MobileMode.Locked);
        var count = Check(state.SharedAgenda(model).Rows.Count == 0 && reader.Reads == 0, "locked mode hides and does not read shared agenda");
        state.Reset();
        return count + Check(state.SharedAgendaFilter == MobileSharedAgendaStatus.All && state.SharedAgenda(model).Rows.Count == 4, "preview reset restores unfiltered shared records");
    }

    private static int CheckProfileDismissal()
    {
        var state = new MobileWorkspaceState();
        var model = new FixtureMobileReadModel();
        state.OpenScheduledPatient("JD-1001", new TimeOnly(8, 30), model);
        state.DismissPatient();
        var count = Check(state.PatientQuery == "" && state.SelectedPatientId is null && !state.ProfileFromSchedule, "closing schedule-origin profile clears temporary query");
        state.SearchPatients("JD-1002");
        state.OpenPatient("JD-1002", model.FindPatients("JD-1002", PatientStatus.All));
        state.DismissPatient();
        return count + Check(state.PatientQuery == "JD-1002" && state.SelectedPatientId is null, "explicit directory search preserved");
    }

    private static int CheckProfileFilter()
    {
        var state = new MobileWorkspaceState();
        var model = new FixtureMobileReadModel();
        state.OpenScheduledPatient("JD-1001", new TimeOnly(8, 30), model);
        state.SetPatientFilter(PatientStatus.Active);
        var count = Check(state.PatientQuery == "" && state.SelectedPatientId is null && state.PatientFilter == PatientStatus.Active, "filter clears schedule-origin search");
        state.SearchPatients("JD-1002");
        state.SetPatientFilter(PatientStatus.All);
        return count + Check(state.PatientQuery == "JD-1002", "filter preserves explicit directory query");
    }

    private static int Check(bool condition, string description) => condition ? 1
        : throw new InvalidOperationException($"Mobile V8 check failed: {description}");

    private sealed class FixedReader(IReadOnlyList<SharedAppointment> rows) : IAppointmentAgendaReader
    {
        public int Reads { get; private set; }
        public IReadOnlyList<SharedAppointment> GetDay(DateOnly day)
        {
            Reads++;
            return rows;
        }
    }
}

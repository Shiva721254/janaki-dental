using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

internal static class ClinicVisitPlanChecks
{
    private const ClinicDemoRole Dentist = ClinicDemoRole.Dentist;
    private const SyntheticVisitPlanTemplate Template = SyntheticVisitPlanTemplate.VisitContext;
    private static SyntheticClinicAppointmentSummary Completed => new("LAB-01", "JD-1001",
        AppointmentFixture.DemoDay, new(9, 0), SyntheticClinicAppointmentStatus.Completed);
    private static SyntheticClinicAppointmentSummary CheckedIn => new("LAB-03", "JD-1003",
        AppointmentFixture.DemoDay, new(10, 0), SyntheticClinicAppointmentStatus.CheckedIn);

    internal static int Run() => TemplateChecks() + ScopeChecks() + SnapshotChecks()
        + LifecycleChecks() + StaleChecks() + ResetChecks() + ReadOnlyChecks();

    private static SyntheticVisitPlanDraftService WithAgenda(AppointmentService appointments)
        => new(new SyntheticPatientService(new InMemorySyntheticPatientRepository(), new SharedSyntheticClinicAppointmentReader(appointments)));

    private static SyntheticVisitPlanDraftService Fresh()
        => WithAgenda(new AppointmentService(new InMemoryAppointmentRepository()));

    private static int TemplateChecks()
    {
        var service = Fresh();
        return Expect(service.Prepare(Dentist, Completed, Template) == new SyntheticVisitPlanDraft(Completed, Template), "Completed exact template")
            + Expect(service.Prepare(Dentist, CheckedIn, SyntheticVisitPlanTemplate.DiscussionPlaceholder) is not null, "Checked-in template")
            + Expect(service.Prepare(Dentist, Completed, SyntheticVisitPlanTemplate.FollowUpPlaceholder) is not null, "Fixed follow-up placeholder")
            + Expect(service.Prepare(Dentist, Completed, SyntheticVisitPlanTemplate.None) is null, "No template rejected")
            + Expect(service.Prepare(Dentist, Completed, (SyntheticVisitPlanTemplate)999) is null, "Invalid template rejected");
    }

    private static int ScopeChecks()
    {
        var service = Fresh();
        var unassigned = CheckedIn with { ClinicNumber = "JD-1002", AppointmentId = "LAB-02" };
        var inactive = new SyntheticVisitPlanDraftService(new SyntheticPatientService(new InactiveFixture(), new FixedReader()));
        return Expect(service.Prepare(ClinicDemoRole.Receptionist, Completed, Template) is null, "Reception denied")
            + Expect(service.Prepare(ClinicDemoRole.Unknown, Completed, Template) is null, "Unknown role denied")
            + Expect(service.Prepare(Dentist, unassigned, Template) is null, "Unassigned denied")
            + Expect(inactive.Prepare(Dentist, Completed, Template) is null, "Inactive assigned record denied")
            + Expect(service.Prepare(Dentist, Completed with { ClinicNumber = "JD-1003" }, Template) is null, "Mismatched patient denied");
    }

    private static int SnapshotChecks()
    {
        var service = Fresh();
        var draft = service.Prepare(Dentist, Completed, Template)!;
        return Expect(service.IsCurrent(Dentist, Completed, draft), "Same snapshot current")
            + Expect(!service.IsCurrent(Dentist, CheckedIn, draft), "Different appointment cannot acknowledge draft")
            + Expect(service.Prepare(Dentist, Completed with { Start = new(9, 15) }, Template) is null, "Altered time denied")
            + Expect(service.Prepare(Dentist, Completed with { Day = Completed.Day.AddDays(1) }, Template) is null, "Altered day denied")
            + Expect(service.Prepare(Dentist, Completed with { Status = SyntheticClinicAppointmentStatus.CheckedIn }, Template) is null, "Altered status denied")
            + Expect(service.Prepare(Dentist, Completed with { AppointmentId = "LAB-0" }, Template) is null, "Partial appointment ID denied");
    }

    private static int LifecycleChecks()
    {
        var state = new SyntheticVisitPlanDraftState();
        var service = Fresh();
        return Expect(!state.Review(service, Dentist, Completed), "No implicit review")
            + Expect(state.Open(service, Dentist, Completed, Template) && !state.Reviewed, "Explicit preview")
            + Expect(state.Review(service, Dentist, Completed) && state.Reviewed, "Explicit review")
            + CheckDiscardAndReopen(state, service);
    }

    private static int CheckDiscardAndReopen(SyntheticVisitPlanDraftState state, SyntheticVisitPlanDraftService service)
    {
        state.Discard();
        return Expect(state.Draft is null && !state.Reviewed, "Discard clears all preparation state")
            + Expect(state.Open(service, Dentist, CheckedIn, Template) && !state.Reviewed, "Other appointment starts unreviewed")
            + Expect(!state.Reconcile(service, ClinicDemoRole.Receptionist, CheckedIn) && state.Draft is null, "Role change clears draft")
            + Expect(!state.Open(service, Dentist, CheckedIn, SyntheticVisitPlanTemplate.None), "Empty template cannot reopen");
    }

    private static int StaleChecks()
    {
        var shared = new AppointmentService(new InMemoryAppointmentRepository());
        var service = WithAgenda(shared);
        var state = new SyntheticVisitPlanDraftState();
        return Expect(state.Open(service, Dentist, CheckedIn, Template), "Checked-in preview")
            + Expect(shared.ChangeStatus("LAB-03", AppointmentStatus.Completed).IsSuccess, "Fixture status transition")
            + Expect(!state.Review(service, Dentist, CheckedIn), "Prior status cannot be acknowledged")
            + Expect(state.Draft is null && !state.Reviewed, "Stale draft discarded")
            + Expect(state.Open(service, Dentist, CheckedIn with { Status = SyntheticClinicAppointmentStatus.Completed }, Template), "New status requires new preview");
    }

    private static int ResetChecks()
    {
        var shared = new AppointmentService(new InMemoryAppointmentRepository());
        var service = WithAgenda(shared);
        var state = new SyntheticVisitPlanDraftState();
        var appointment = NewCheckedIn();
        return Expect(shared.Schedule("LAB-99", new(appointment.Day, appointment.Start, 30, appointment.ClinicNumber, "T01", 1)).IsSuccess, "New fixture schedule")
            + Expect(shared.ChangeStatus("LAB-99", AppointmentStatus.CheckedIn).IsSuccess, "New fixture check-in")
            + Expect(state.Open(service, Dentist, appointment, Template), "New fixture preview")
            + CheckReset(shared, service, state, appointment);
    }

    private static SyntheticClinicAppointmentSummary NewCheckedIn()
        => new("LAB-99", "JD-1001", AppointmentFixture.DemoDay.AddDays(1), new(10, 0), SyntheticClinicAppointmentStatus.CheckedIn);

    private static int CheckReset(AppointmentService shared, SyntheticVisitPlanDraftService service,
        SyntheticVisitPlanDraftState state, SyntheticClinicAppointmentSummary appointment)
    {
        shared.Reset();
        return Expect(!state.Reconcile(service, Dentist, appointment), "Removed appointment invalidates preview")
            + Expect(state.Draft is null && !state.Reviewed, "Reset clears stale draft")
            + Expect(service.Prepare(Dentist, appointment, Template) is null, "Removed appointment cannot reopen");
    }

    private static int ReadOnlyChecks()
    {
        var shared = new AppointmentService(new InMemoryAppointmentRepository());
        var service = WithAgenda(shared);
        var before = shared.GetHistory().ToArray();
        var state = new SyntheticVisitPlanDraftState();
        return Expect(state.Open(service, Dentist, Completed, Template), "Read-only preview")
            + Expect(state.Review(service, Dentist, Completed), "Read-only acknowledgment")
            + Expect(before.SequenceEqual(shared.GetHistory()), "Appointment history unchanged")
            + Expect(shared.GetDay(AppointmentFixture.DemoDay)[0].Status == AppointmentStatus.Completed, "Appointment status unchanged");
    }

    private static int Expect(bool condition, string description)
        => condition ? 1 : throw new InvalidOperationException($"Clinic V9 synthetic check failed: {description}");

    private sealed class InactiveFixture : ISyntheticPatientRepository
    {
        public IReadOnlyList<SyntheticPatient> Snapshot() => [new("JD-1001", "Demo Patient A", "DEMO-1001", false, true)];
        public SyntheticPatient? TryAdd(SyntheticRegistrationDraft draft) => throw new NotSupportedException();
    }

    private sealed class FixedReader : ISyntheticClinicAppointmentReader
    {
        public IReadOnlyList<SyntheticClinicAppointmentSummary> FindForPatient(string clinicNumber) => [Completed];
    }
}

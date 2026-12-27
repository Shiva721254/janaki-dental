using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

public static class ClinicV12Checks
{
    private const ClinicDemoRole Dentist = ClinicDemoRole.Dentist;
    private const SyntheticVisitPlanTemplate Template = SyntheticVisitPlanTemplate.VisitContext;
    private static SyntheticClinicAppointmentSummary Completed => new("LAB-01", "JD-1001",
        AppointmentFixture.DemoDay, new(9, 0), SyntheticClinicAppointmentStatus.Completed);
    private static SyntheticClinicAppointmentSummary CheckedIn => new("LAB-03", "JD-1003",
        AppointmentFixture.DemoDay, new(10, 0), SyntheticClinicAppointmentStatus.CheckedIn);

    public static int Run() => Prerequisites() + Lifecycle() + DiscardAndReset() + CheckedInTransition()
        + ScopeAndRemoval() + AmbiguousAfterPreview() + ReadOnlyChecks();

    private static SyntheticVisitPlanDraftService WithAgenda(AppointmentService appointments, ISyntheticPatientRepository? patients = null)
        => new(new SyntheticPatientService(patients ?? new InMemorySyntheticPatientRepository(), new SharedSyntheticClinicAppointmentReader(appointments)));

    private static SyntheticVisitPlanDraftService Fresh() => WithAgenda(new AppointmentService(new InMemoryAppointmentRepository()));

    private static int Prerequisites()
    {
        var service = Fresh();
        var state = new SyntheticVisitPlanDraftState();
        return Expect(!state.OpenCloseout(service, Dentist, Completed), "No template denied")
            + Expect(!state.ReviewCloseout(service, Dentist, Completed), "No implicit closeout review")
            + Expect(state.Open(service, Dentist, Completed, Template), "Current template prepared")
            + Expect(!state.OpenCloseout(service, Dentist, Completed), "Unreviewed template denied")
            + Expect(state.Review(service, Dentist, Completed), "Template reviewed")
            + PendingFollowUp(service, state);
    }

    private static int PendingFollowUp(SyntheticVisitPlanDraftService service, SyntheticVisitPlanDraftState state)
        => Expect(!state.OpenCloseout(service, Dentist, Completed), "Unacknowledged follow-up denied")
            + Expect(state.OpenFollowUp(service, Dentist, Completed), "Follow-up preview")
            + Expect(!state.OpenCloseout(service, Dentist, Completed), "Preview alone denied")
            + Expect(state.AcknowledgeFollowUp(service, Dentist, Completed), "Follow-up acknowledged")
            + Expect(state.CanReviewCloseout(Completed), "Completed visit eligible")
            + Expect(!state.ReviewCloseout(service, Dentist, Completed), "Still needs explicit closeout preview")
            + Expect(state.Closeout == SyntheticVisitCloseoutStage.None, "Denied transitions retain eligibility");

    private static int Lifecycle()
    {
        var service = Fresh();
        var state = Acknowledged(service, Completed);
        return Expect(state.OpenCloseout(service, Dentist, Completed), "Explicit handover preview")
            + Expect(state.Closeout == SyntheticVisitCloseoutStage.Preview, "Preview stage")
            + Expect(!state.OpenCloseout(service, Dentist, Completed), "Repeat preview denied")
            + Expect(state.ReviewCloseout(service, Dentist, Completed), "Explicit handover review")
            + Expect(state.Closeout == SyntheticVisitCloseoutStage.Reviewed, "Reviewed stage")
            + Expect(!state.ReviewCloseout(service, Dentist, Completed), "Repeat review denied")
            + Expect(state.Draft?.Appointment == Completed && state.Reviewed, "Exact reviewed template retained");
    }

    private static int DiscardAndReset()
    {
        var service = Fresh();
        var state = Acknowledged(service, Completed);
        state.OpenCloseout(service, Dentist, Completed);
        state.DiscardCloseout();
        return Expect(state.Closeout == SyntheticVisitCloseoutStage.None, "Separate discard clears closeout")
            + Expect(state.CanReviewCloseout(Completed), "Separate discard retains follow-up and template")
            + Expect(!state.ReviewCloseout(service, Dentist, Completed), "Discarded preview cannot be reviewed")
            + ResetFollowUp(service, state);
    }

    private static int ResetFollowUp(SyntheticVisitPlanDraftService service, SyntheticVisitPlanDraftState state)
    {
        state.OpenCloseout(service, Dentist, Completed);
        state.ReviewCloseout(service, Dentist, Completed);
        state.DiscardFollowUp();
        var checks = Expect(state.Closeout == SyntheticVisitCloseoutStage.None && state.Reviewed, "Discard follow-up invalidates handover")
            + Expect(!state.CanReviewCloseout(Completed), "Follow-up prerequisite restored");
        state.Discard();
        return checks + Expect(Cleared(state), "Discard template clears all state");
    }

    private static int CheckedInTransition()
    {
        var shared = new AppointmentService(new InMemoryAppointmentRepository());
        var service = WithAgenda(shared);
        var state = Acknowledged(service, CheckedIn);
        var current = CheckedIn with { Status = SyntheticClinicAppointmentStatus.Completed };
        return Expect(!state.CanReviewCloseout(CheckedIn), "Checked-in is not completed")
            + Expect(!state.OpenCloseout(service, Dentist, CheckedIn), "Checked-in handover denied")
            + Expect(shared.ChangeStatus("LAB-03", AppointmentStatus.Completed).IsSuccess, "Fixture completed in appointment workspace")
            + Expect(!state.OpenCloseout(service, Dentist, current) && Cleared(state), "New status needs fresh review")
            + Expect(Acknowledged(service, current).OpenCloseout(service, Dentist, current), "Fresh completed review eligible");
    }

    private static int ScopeAndRemoval()
        => RoleAndIdentity() + RemovedAppointment();

    private static int RoleAndIdentity()
    {
        var service = Fresh();
        var state = Acknowledged(service, Completed);
        var first = Expect(!state.OpenCloseout(service, ClinicDemoRole.Receptionist, Completed) && Cleared(state), "Reception change clears scope");
        state = Acknowledged(service, Completed);
        state.OpenCloseout(service, Dentist, Completed);
        return first + Expect(!state.ReviewCloseout(service, Dentist, Completed with { ClinicNumber = "JD-1003" }) && Cleared(state), "Wrong patient clears scope");
    }

    private static int RemovedAppointment()
    {
        var shared = new AppointmentService(new InMemoryAppointmentRepository());
        var appointment = Completed with { AppointmentId = "LAB-99", Day = Completed.Day.AddDays(1) };
        var service = WithAgenda(shared);
        return Expect(shared.Schedule("LAB-99", new(appointment.Day, appointment.Start, 30, appointment.ClinicNumber, "T01", 1)).IsSuccess, "Fixture schedule")
            + Expect(shared.ChangeStatus("LAB-99", AppointmentStatus.CheckedIn).IsSuccess, "Fixture check-in")
            + Expect(shared.ChangeStatus("LAB-99", AppointmentStatus.Completed).IsSuccess, "Fixture complete")
            + CheckRemoved(shared, service, appointment);
    }

    private static int CheckRemoved(AppointmentService shared, SyntheticVisitPlanDraftService service, SyntheticClinicAppointmentSummary appointment)
    {
        var state = Acknowledged(service, appointment);
        var first = Expect(state.OpenCloseout(service, Dentist, appointment), "Preview before agenda reset");
        shared.Reset();
        return first + Expect(!state.ReviewCloseout(service, Dentist, appointment) && Cleared(state), "Reset removes reviewed appointment")
            + Expect(!state.OpenCloseout(service, Dentist, appointment), "Removed appointment unavailable");
    }

    private static int AmbiguousAfterPreview()
    {
        var reader = new ChangingReader { Rows = [Completed] };
        var service = new SyntheticVisitPlanDraftService(new SyntheticPatientService(new InMemorySyntheticPatientRepository(), reader));
        var state = Acknowledged(service, Completed);
        var first = Expect(state.OpenCloseout(service, Dentist, Completed), "Unique closeout preview");
        reader.Rows = [Completed, Completed with { Status = SyntheticClinicAppointmentStatus.Scheduled }];
        return first + Expect(!state.ReviewCloseout(service, Dentist, Completed) && Cleared(state), "Mixed-status duplicate invalidates exact review")
            + Expect(!state.Open(service, Dentist, Completed, Template), "Ambiguous exact visit cannot reopen");
    }

    private static int ReadOnlyChecks()
    {
        var shared = new AppointmentService(new InMemoryAppointmentRepository());
        var patients = new InMemorySyntheticPatientRepository();
        var history = shared.GetHistory().ToArray();
        var rows = patients.Snapshot().ToArray();
        var service = WithAgenda(shared, patients);
        var state = Acknowledged(service, Completed);
        return Expect(state.OpenCloseout(service, Dentist, Completed) && state.ReviewCloseout(service, Dentist, Completed), "Closeout is read-only review")
            + Expect(history.SequenceEqual(shared.GetHistory()) && rows.SequenceEqual(patients.Snapshot()), "No appointment or patient changes");
    }

    private static SyntheticVisitPlanDraftState Acknowledged(SyntheticVisitPlanDraftService service, SyntheticClinicAppointmentSummary appointment)
    {
        var state = new SyntheticVisitPlanDraftState();
        if (!state.Open(service, Dentist, appointment, Template) || !state.Review(service, Dentist, appointment)
            || !state.OpenFollowUp(service, Dentist, appointment) || !state.AcknowledgeFollowUp(service, Dentist, appointment))
            throw new InvalidOperationException("Fixture must support the reviewed fictional handover.");
        return state;
    }

    private static bool Cleared(SyntheticVisitPlanDraftState state)
        => state.Draft is null && !state.Reviewed && state.FollowUp == SyntheticFollowUpStage.None
            && state.Closeout == SyntheticVisitCloseoutStage.None;

    private static int Expect(bool condition, string description)
        => condition ? 1 : throw new InvalidOperationException($"Clinic V12 synthetic check failed: {description}");

    private sealed class ChangingReader : ISyntheticClinicAppointmentReader
    {
        public IReadOnlyList<SyntheticClinicAppointmentSummary> Rows { get; set; } = [];
        public IReadOnlyList<SyntheticClinicAppointmentSummary> FindForPatient(string clinicNumber) => Rows;
    }
}

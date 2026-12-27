using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

internal static class ClinicFollowUpChecks
{
    private const ClinicDemoRole Dentist = ClinicDemoRole.Dentist;
    private const SyntheticVisitPlanTemplate Template = SyntheticVisitPlanTemplate.VisitContext;
    private static SyntheticClinicAppointmentSummary Completed => new("LAB-01", "JD-1001",
        AppointmentFixture.DemoDay, new(9, 0), SyntheticClinicAppointmentStatus.Completed);
    private static SyntheticClinicAppointmentSummary CheckedIn => new("LAB-03", "JD-1003",
        AppointmentFixture.DemoDay, new(10, 0), SyntheticClinicAppointmentStatus.CheckedIn);

    public static int Run() => Prerequisites() + Lifecycle() + DiscardAndReset() + RoleScope()
        + IdentityScope() + StaleBeforePreview() + StaleBeforeAcknowledge() + RemovedAppointment() + ReadOnlyChecks();

    private static SyntheticVisitPlanDraftService WithAgenda(AppointmentService appointments, ISyntheticPatientRepository? patients = null)
        => new(new SyntheticPatientService(patients ?? new InMemorySyntheticPatientRepository(), new SharedSyntheticClinicAppointmentReader(appointments)));

    private static SyntheticVisitPlanDraftService Fresh() => WithAgenda(new AppointmentService(new InMemoryAppointmentRepository()));

    private static int Prerequisites()
    {
        var state = new SyntheticVisitPlanDraftState();
        var service = Fresh();
        return Expect(!state.OpenFollowUp(service, Dentist, Completed), "No plan preview denied")
            + Expect(!state.AcknowledgeFollowUp(service, Dentist, Completed), "No implicit acknowledgment")
            + Expect(state.Open(service, Dentist, Completed, Template), "Current visit template selected")
            + Expect(!state.OpenFollowUp(service, Dentist, Completed), "Unreviewed visit plan denied")
            + Expect(!state.AcknowledgeFollowUp(service, Dentist, Completed), "Unreviewed template acknowledgment denied")
            + Expect(state.Draft is not null && !state.Reviewed && state.FollowUp == SyntheticFollowUpStage.None, "Valid visit preview retained");
    }

    private static int Lifecycle()
    {
        var service = Fresh();
        var state = Reviewed(service, Completed);
        return Expect(!state.AcknowledgeFollowUp(service, Dentist, Completed), "No implicit follow-up preview")
            + Expect(state.OpenFollowUp(service, Dentist, Completed) && state.FollowUp == SyntheticFollowUpStage.Preview, "Explicit follow-up preview")
            + Expect(!state.OpenFollowUp(service, Dentist, Completed), "Duplicate preview transition denied")
            + Expect(state.AcknowledgeFollowUp(service, Dentist, Completed) && state.FollowUp == SyntheticFollowUpStage.Acknowledged, "Explicit acknowledgment")
            + Expect(!state.AcknowledgeFollowUp(service, Dentist, Completed), "Duplicate acknowledgment denied")
            + Expect(state.Draft?.Appointment == Completed && state.Reviewed, "Reviewed exact visit context retained");
    }

    private static int DiscardAndReset()
    {
        var service = Fresh();
        var state = Reviewed(service, Completed);
        state.OpenFollowUp(service, Dentist, Completed);
        state.DiscardFollowUp();
        return Expect(state.FollowUp == SyntheticFollowUpStage.None && state.Reviewed, "Separate discard retains reviewed visit")
            + Expect(!state.AcknowledgeFollowUp(service, Dentist, Completed), "Discarded preview cannot be acknowledged")
            + Expect(state.OpenFollowUp(service, Dentist, Completed), "Review may be explicitly reopened")
            + FullDiscard(service, state);
    }

    private static int FullDiscard(SyntheticVisitPlanDraftService service, SyntheticVisitPlanDraftState state)
    {
        state.AcknowledgeFollowUp(service, Dentist, Completed);
        state.Discard();
        return Expect(Cleared(state), "Discard visit resets follow-up lifecycle")
            + Expect(state.Open(service, Dentist, CheckedIn, Template) && !state.Reviewed, "Other appointment begins unreviewed")
            + Expect(!state.OpenFollowUp(service, Dentist, CheckedIn), "Other appointment needs independent visit review")
            + Expect(state.FollowUp == SyntheticFollowUpStage.None, "No leaked follow-up state");
    }

    private static int RoleScope()
    {
        var service = Fresh();
        var state = Reviewed(service, Completed);
        var first = Expect(!state.OpenFollowUp(service, ClinicDemoRole.Receptionist, Completed) && Cleared(state), "Reception change before preview clears visit");
        state = Reviewed(service, Completed);
        state.OpenFollowUp(service, Dentist, Completed);
        return first + Expect(!state.AcknowledgeFollowUp(service, ClinicDemoRole.Unknown, Completed) && Cleared(state), "Unknown role before acknowledgment clears visit");
    }

    private static int IdentityScope()
    {
        var service = Fresh();
        var state = Reviewed(service, Completed);
        state.OpenFollowUp(service, Dentist, Completed);
        var first = Expect(!state.AcknowledgeFollowUp(service, Dentist, Completed with { ClinicNumber = "JD-1002" }) && Cleared(state), "Different patient denied");
        state = Reviewed(service, Completed);
        return first + Expect(!state.OpenFollowUp(service, Dentist, Completed with { Start = new(9, 15) }) && Cleared(state), "Different slot denied");
    }

    private static int StaleBeforePreview()
    {
        var shared = new AppointmentService(new InMemoryAppointmentRepository());
        var service = WithAgenda(shared);
        var state = Reviewed(service, CheckedIn);
        return Expect(shared.ChangeStatus("LAB-03", AppointmentStatus.Completed).IsSuccess, "Fixture completed")
            + Expect(!state.OpenFollowUp(service, Dentist, CheckedIn), "Old status before preview denied")
            + Expect(Cleared(state), "Old status clears reviewed plan and follow-up");
    }

    private static int StaleBeforeAcknowledge()
    {
        var shared = new AppointmentService(new InMemoryAppointmentRepository());
        var service = WithAgenda(shared);
        var state = Reviewed(service, CheckedIn);
        return Expect(state.OpenFollowUp(service, Dentist, CheckedIn), "Checked-in preview allowed")
            + Expect(shared.ChangeStatus("LAB-03", AppointmentStatus.Completed).IsSuccess, "Current appointment status changed")
            + Expect(!state.AcknowledgeFollowUp(service, Dentist, CheckedIn) && Cleared(state), "Stale follow-up acknowledgment denied")
            + Expect(!state.AcknowledgeFollowUp(service, Dentist, CheckedIn with { Status = SyntheticClinicAppointmentStatus.Completed }), "Fresh completed context requires independent review");
    }

    private static int RemovedAppointment()
    {
        var shared = new AppointmentService(new InMemoryAppointmentRepository());
        var appointment = new SyntheticClinicAppointmentSummary("LAB-99", "JD-1001", AppointmentFixture.DemoDay.AddDays(1), new(10, 0), SyntheticClinicAppointmentStatus.CheckedIn);
        var service = WithAgenda(shared);
        return Expect(shared.Schedule("LAB-99", new(appointment.Day, appointment.Start, 30, appointment.ClinicNumber, "T01", 1)).IsSuccess, "Fictional scheduled fixture")
            + Expect(shared.ChangeStatus("LAB-99", AppointmentStatus.CheckedIn).IsSuccess, "Fictional checked-in fixture")
            + CheckRemoved(shared, service, appointment);
    }

    private static int CheckRemoved(AppointmentService shared, SyntheticVisitPlanDraftService service, SyntheticClinicAppointmentSummary appointment)
    {
        var state = Reviewed(service, appointment);
        var first = Expect(state.OpenFollowUp(service, Dentist, appointment), "Preview before agenda reset");
        shared.Reset();
        return first + Expect(!state.AcknowledgeFollowUp(service, Dentist, appointment) && Cleared(state), "Removed appointment denied at acknowledgment")
            + Expect(!state.Open(service, Dentist, appointment, Template), "Removed appointment cannot reopen");
    }

    private static int ReadOnlyChecks()
    {
        var shared = new AppointmentService(new InMemoryAppointmentRepository());
        var patients = new InMemorySyntheticPatientRepository();
        var history = shared.GetHistory().ToArray();
        var patientRows = patients.Snapshot().ToArray();
        var service = WithAgenda(shared, patients);
        var state = Reviewed(service, Completed);
        return Expect(state.OpenFollowUp(service, Dentist, Completed), "Completed follow-up preview")
            + Expect(state.AcknowledgeFollowUp(service, Dentist, Completed), "Completed exact follow-up acknowledgment")
            + Expect(history.SequenceEqual(shared.GetHistory()) && patientRows.SequenceEqual(patients.Snapshot()), "No appointment or patient writes");
    }

    private static SyntheticVisitPlanDraftState Reviewed(SyntheticVisitPlanDraftService service, SyntheticClinicAppointmentSummary appointment)
    {
        var state = new SyntheticVisitPlanDraftState();
        if (!state.Open(service, Dentist, appointment, Template) || !state.Review(service, Dentist, appointment))
            throw new InvalidOperationException("Fixture must support the reviewed visit context.");
        return state;
    }

    private static bool Cleared(SyntheticVisitPlanDraftState state)
        => state.Draft is null && !state.Reviewed && state.FollowUp == SyntheticFollowUpStage.None;

    private static int Expect(bool condition, string description)
        => condition ? 1 : throw new InvalidOperationException($"Clinic V10 synthetic check failed: {description}");
}

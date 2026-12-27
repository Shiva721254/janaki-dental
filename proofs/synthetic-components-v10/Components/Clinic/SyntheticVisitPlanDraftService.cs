namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

public enum SyntheticVisitPlanTemplate { None, VisitContext, DiscussionPlaceholder, FollowUpPlaceholder }
public enum SyntheticFollowUpStage { None, Preview, Acknowledged }

public sealed record SyntheticVisitPlanDraft(SyntheticClinicAppointmentSummary Appointment, SyntheticVisitPlanTemplate Template);

public interface ISyntheticVisitPlanDraftService
{
    SyntheticVisitPlanDraft? Prepare(ClinicDemoRole role, SyntheticClinicAppointmentSummary appointment, SyntheticVisitPlanTemplate selection);
    bool IsCurrent(ClinicDemoRole role, SyntheticClinicAppointmentSummary appointment, SyntheticVisitPlanDraft draft);
}

/// <summary>Scoped review of fixed fictional planning templates only; no clinical decisions or writes.</summary>
public sealed class SyntheticVisitPlanDraftService(ISyntheticPatientService patients) : ISyntheticVisitPlanDraftService
{
    public SyntheticVisitPlanDraft? Prepare(ClinicDemoRole role, SyntheticClinicAppointmentSummary appointment, SyntheticVisitPlanTemplate selection)
        => IsTemplate(selection) && MatchesCurrent(role, appointment) ? new(appointment, selection) : null;

    public bool IsCurrent(ClinicDemoRole role, SyntheticClinicAppointmentSummary appointment, SyntheticVisitPlanDraft draft)
        => draft.Appointment == appointment && IsTemplate(draft.Template) && MatchesCurrent(role, appointment);

    private bool MatchesCurrent(ClinicDemoRole role, SyntheticClinicAppointmentSummary appointment)
        => role == ClinicDemoRole.Dentist && appointment.CanReview
            && patients.GetAppointmentReview(role, appointment.ClinicNumber, appointment.AppointmentId) == appointment;

    private static bool IsTemplate(SyntheticVisitPlanTemplate selection)
        => selection is SyntheticVisitPlanTemplate.VisitContext or SyntheticVisitPlanTemplate.DiscussionPlaceholder
            or SyntheticVisitPlanTemplate.FollowUpPlaceholder;
}

/// <summary>Component-local draft state, discarded on scope changes or preview disposal.</summary>
public sealed class SyntheticVisitPlanDraftState
{
    public SyntheticVisitPlanDraft? Draft { get; private set; }
    public bool Reviewed { get; private set; }
    public SyntheticFollowUpStage FollowUp { get; private set; }

    public bool Open(ISyntheticVisitPlanDraftService service, ClinicDemoRole role,
        SyntheticClinicAppointmentSummary appointment, SyntheticVisitPlanTemplate selection)
    {
        Discard();
        Draft = service.Prepare(role, appointment, selection);
        return Draft is not null;
    }

    public bool Review(ISyntheticVisitPlanDraftService service, ClinicDemoRole role, SyntheticClinicAppointmentSummary appointment)
    {
        if (!Reconcile(service, role, appointment))
            return false;
        Reviewed = true;
        return true;
    }

    public bool Reconcile(ISyntheticVisitPlanDraftService service, ClinicDemoRole role, SyntheticClinicAppointmentSummary appointment)
    {
        if (Draft is not null && service.IsCurrent(role, appointment, Draft))
            return true;
        Discard();
        return false;
    }

    public bool OpenFollowUp(ISyntheticVisitPlanDraftService service, ClinicDemoRole role, SyntheticClinicAppointmentSummary appointment)
    {
        if (!Reconcile(service, role, appointment) || !Reviewed || FollowUp != SyntheticFollowUpStage.None)
            return false;
        FollowUp = SyntheticFollowUpStage.Preview;
        return true;
    }

    public bool AcknowledgeFollowUp(ISyntheticVisitPlanDraftService service, ClinicDemoRole role, SyntheticClinicAppointmentSummary appointment)
    {
        if (!Reconcile(service, role, appointment) || !Reviewed || FollowUp != SyntheticFollowUpStage.Preview)
            return false;
        FollowUp = SyntheticFollowUpStage.Acknowledged;
        return true;
    }

    public void DiscardFollowUp() => FollowUp = SyntheticFollowUpStage.None;

    public void Discard()
    {
        Draft = null;
        Reviewed = false;
        DiscardFollowUp();
    }
}

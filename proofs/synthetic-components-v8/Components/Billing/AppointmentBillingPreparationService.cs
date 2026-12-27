using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public sealed record AppointmentBillingDraft(string AppointmentId, string PatientId, DateOnly Day, TimeOnly Start,
    int DurationMinutes, int Chair, BillingCatalogueItem Item)
{
    public decimal Total => Item.UnitPrice;
}

public sealed record AppointmentBillingPreview(long Token, AppointmentBillingDraft Draft);

public enum AppointmentBillingIssue { None, NotEligible, Duplicate, InvalidPreview, StaleAppointment }

public interface IAppointmentBillingRepository
{
    IReadOnlyList<AppointmentBillingDraft> Snapshot();
    bool TryAdd(AppointmentBillingDraft draft);
    bool Contains(string appointmentId);
    void Clear();
}

public sealed class InMemoryAppointmentBillingRepository : IAppointmentBillingRepository
{
    private readonly Dictionary<string, AppointmentBillingDraft> drafts = new(StringComparer.Ordinal);

    public IReadOnlyList<AppointmentBillingDraft> Snapshot() => Array.AsReadOnly(drafts.Values.ToArray());

    public bool TryAdd(AppointmentBillingDraft draft) => drafts.TryAdd(draft.AppointmentId, draft);

    public bool Contains(string appointmentId) => drafts.ContainsKey(appointmentId);

    public void Clear() => drafts.Clear();
}

public interface IAppointmentBillingPreparationService
{
    IReadOnlyList<AppointmentBillingDraft> Eligible(DateOnly day);
    IReadOnlyList<AppointmentBillingDraft> Prepared(DateOnly day);
    AppointmentBillingPreview? Preview { get; }
    AppointmentBillingIssue BeginPreview(DateOnly day, string? appointmentId);
    AppointmentBillingIssue Confirm(long token);
    AppointmentBillingIssue Discard(long token);
    void Reset();
}

/// <summary>Single-session synthetic preparation only: no invoice, tax, payment, patient record or persistence.</summary>
public sealed class AppointmentBillingPreparationService(IAppointmentAgendaReader agenda, IBillingCatalogue catalogue,
    IAppointmentBillingRepository repository) : IAppointmentBillingPreparationService
{
    private long nextToken;
    public AppointmentBillingPreview? Preview { get; private set; }

    public IReadOnlyList<AppointmentBillingDraft> Eligible(DateOnly day) => Candidates(day)
        .Where(draft => !repository.Contains(draft.AppointmentId)).ToArray();

    public IReadOnlyList<AppointmentBillingDraft> Prepared(DateOnly day) => repository.Snapshot()
        .Where(draft => draft.Day == day).OrderBy(draft => draft.Start).ThenBy(draft => draft.AppointmentId).ToArray();

    public AppointmentBillingIssue BeginPreview(DateOnly day, string? appointmentId)
    {
        Preview = null;
        if (appointmentId is null) return AppointmentBillingIssue.NotEligible;
        if (repository.Contains(appointmentId)) return AppointmentBillingIssue.Duplicate;
        var draft = FindCandidate(day, appointmentId);
        if (draft is null) return AppointmentBillingIssue.NotEligible;
        Preview = new(++nextToken, draft);
        return AppointmentBillingIssue.None;
    }

    public AppointmentBillingIssue Confirm(long token)
    {
        if (Preview is not { } preview || preview.Token != token) return AppointmentBillingIssue.InvalidPreview;
        Preview = null;
        var draft = preview.Draft;
        if (repository.Contains(draft.AppointmentId)) return AppointmentBillingIssue.Duplicate;
        if (FindCandidate(draft.Day, draft.AppointmentId) != draft) return AppointmentBillingIssue.StaleAppointment;
        return repository.TryAdd(draft) ? AppointmentBillingIssue.None : AppointmentBillingIssue.Duplicate;
    }

    public AppointmentBillingIssue Discard(long token)
    {
        if (Preview?.Token != token) return AppointmentBillingIssue.InvalidPreview;
        Preview = null;
        return AppointmentBillingIssue.None;
    }

    public void Reset()
    {
        Preview = null;
        repository.Clear();
    }

    private AppointmentBillingDraft? FindCandidate(DateOnly day, string appointmentId) => Candidates(day)
        .SingleOrDefault(draft => draft.AppointmentId == appointmentId);

    private IEnumerable<AppointmentBillingDraft> Candidates(DateOnly day) => !AppointmentFixture.IsDemoDay(day) ? [] :
        agenda.GetDay(day).Where(item => item.Day == day).GroupBy(item => item.Id, StringComparer.Ordinal)
            .Where(group => group.Count() == 1).Select(group => Project(group.Single()))
            .OfType<AppointmentBillingDraft>().OrderBy(draft => draft.Start).ThenBy(draft => draft.AppointmentId);

    private AppointmentBillingDraft? Project(Appointment item)
    {
        var catalogueItem = catalogue.Find(item.TreatmentId);
        if (!IsCompleteFixture(item) || catalogueItem is null || catalogueItem.UnitPrice <= 0) return null;
        return new(item.Id, item.PatientId, item.Day, item.Start, item.DurationMinutes, item.Chair, catalogueItem);
    }

    private static bool IsCompleteFixture(Appointment item) => item.Status == AppointmentStatus.Completed &&
        AppointmentRules.IsValidId(item.Id) && IsPatientId(item.PatientId) &&
        item.Chair is 1 or 2 && AppointmentRules.ValidSlot(item.Start, item.DurationMinutes);

    private static bool IsPatientId(string id) => id is { Length: >= 4 and <= 12 } &&
        id.StartsWith("JD-", StringComparison.Ordinal) && id.AsSpan(3).ToString().All(char.IsAsciiDigit);
}



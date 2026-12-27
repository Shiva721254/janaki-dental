using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public sealed record AppointmentBillingDraft(string AppointmentId, string PatientId, DateOnly Day, TimeOnly Start,
    int DurationMinutes, int Chair, BillingCatalogueItem Item)
{
    public decimal Total => Item.UnitPrice;
}

public sealed record AppointmentBillingPreview(long Token, AppointmentBillingDraft Draft);

public enum AppointmentBillingIssue { None, NotEligible, Duplicate, InvalidPreview, StaleAppointment, AlreadyReconciled }

public enum AppointmentBillingReviewState { NotReviewed, Reconciled, Stale }

public interface IAppointmentBillingRepository
{
    IReadOnlyList<AppointmentBillingDraft> Snapshot();
    bool TryAdd(AppointmentBillingDraft draft);
    bool Contains(string appointmentId);
    bool IsReconciled(string appointmentId);
    bool TryReconcile(AppointmentBillingDraft draft);
    void Clear();
}

public sealed class InMemoryAppointmentBillingRepository : IAppointmentBillingRepository
{
    private readonly Dictionary<string, AppointmentBillingDraft> drafts = new(StringComparer.Ordinal);
    private readonly HashSet<string> acknowledged = new(StringComparer.Ordinal);

    public IReadOnlyList<AppointmentBillingDraft> Snapshot() => Array.AsReadOnly(drafts.Values.ToArray());

    public bool TryAdd(AppointmentBillingDraft draft) => drafts.TryAdd(draft.AppointmentId, draft);

    public bool Contains(string appointmentId) => drafts.ContainsKey(appointmentId);

    public bool IsReconciled(string appointmentId) => acknowledged.Contains(appointmentId);

    public bool TryReconcile(AppointmentBillingDraft draft) => drafts.TryGetValue(draft.AppointmentId, out var saved)
        && saved == draft && acknowledged.Add(draft.AppointmentId);

    public void Clear()
    {
        drafts.Clear();
        acknowledged.Clear();
    }
}

public interface IAppointmentBillingDailyReader
{
    AppointmentBillingDailySummary? GetDailySummary(DateOnly day);
}

public interface IAppointmentBillingPreparationService : IAppointmentBillingDailyReader
{
    IReadOnlyList<AppointmentBillingDraft> Eligible(DateOnly day);
    IReadOnlyList<AppointmentBillingDraft> Prepared(DateOnly day);
    AppointmentBillingPreview? Preview { get; }
    AppointmentBillingPreview? ReconciliationPreview { get; }
    AppointmentBillingReviewState ReviewState(AppointmentBillingDraft draft);
    AppointmentBillingIssue BeginReconciliation(DateOnly day, string? appointmentId);
    AppointmentBillingIssue ConfirmReconciliation(long token);
    AppointmentBillingIssue DiscardReconciliation(long token);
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
    public AppointmentBillingPreview? ReconciliationPreview { get; private set; }

    public IReadOnlyList<AppointmentBillingDraft> Eligible(DateOnly day) => Candidates(day)
        .Where(draft => !repository.Contains(draft.AppointmentId)).ToArray();

    public IReadOnlyList<AppointmentBillingDraft> Prepared(DateOnly day) => repository.Snapshot()
        .Where(draft => draft.Day == day).OrderBy(draft => draft.Start).ThenBy(draft => draft.AppointmentId).ToArray();

    public AppointmentBillingDailySummary? GetDailySummary(DateOnly day)
    {
        if (!AppointmentFixture.IsDemoDay(day)) return null;
        var candidates = Candidates(day).ToArray();
        var saved = repository.Snapshot();
        var eligible = candidates.Where(draft => !saved.Any(item => item.AppointmentId == draft.AppointmentId)).ToArray();
        var prepared = saved.Where(draft => draft.Day == day).OrderBy(draft => draft.Start).ThenBy(draft => draft.AppointmentId)
            .Select(draft => new AppointmentBillingDailyRow(draft, CurrentReviewState(candidates.Contains(draft), draft.AppointmentId))).ToArray();
        return new(day, Array.AsReadOnly(eligible), Array.AsReadOnly(prepared));
    }

    public AppointmentBillingIssue BeginPreview(DateOnly day, string? appointmentId)
    {
        Preview = null;
        ReconciliationPreview = null;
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

    public AppointmentBillingReviewState ReviewState(AppointmentBillingDraft draft)
    {
        var current = repository.Snapshot().Contains(draft) && FindCandidate(draft.Day, draft.AppointmentId) == draft;
        return CurrentReviewState(current, draft.AppointmentId);
    }

    private AppointmentBillingReviewState CurrentReviewState(bool current, string appointmentId) => !current
        ? AppointmentBillingReviewState.Stale : repository.IsReconciled(appointmentId)
        ? AppointmentBillingReviewState.Reconciled : AppointmentBillingReviewState.NotReviewed;

    public AppointmentBillingIssue BeginReconciliation(DateOnly day, string? appointmentId)
    {
        ReconciliationPreview = null;
        Preview = null;
        var matches = Prepared(day).Where(item => item.AppointmentId == appointmentId).Take(2).ToArray();
        if (matches.Length != 1) return AppointmentBillingIssue.NotEligible;
        var draft = matches[0];
        var issue = ReconciliationIssue(draft);
        if (issue == AppointmentBillingIssue.None) ReconciliationPreview = new(++nextToken, draft);
        return issue;
    }

    public AppointmentBillingIssue ConfirmReconciliation(long token)
    {
        if (ReconciliationPreview is not { } preview || preview.Token != token) return AppointmentBillingIssue.InvalidPreview;
        ReconciliationPreview = null;
        var issue = ReconciliationIssue(preview.Draft);
        if (issue != AppointmentBillingIssue.None) return issue;
        return repository.TryReconcile(preview.Draft) ? AppointmentBillingIssue.None : AppointmentBillingIssue.AlreadyReconciled;
    }

    public AppointmentBillingIssue DiscardReconciliation(long token)
    {
        if (ReconciliationPreview?.Token != token) return AppointmentBillingIssue.InvalidPreview;
        ReconciliationPreview = null;
        return AppointmentBillingIssue.None;
    }

    private AppointmentBillingIssue ReconciliationIssue(AppointmentBillingDraft draft) => ReviewState(draft) switch
    {
        AppointmentBillingReviewState.Stale => AppointmentBillingIssue.StaleAppointment,
        AppointmentBillingReviewState.Reconciled => AppointmentBillingIssue.AlreadyReconciled,
        _ => AppointmentBillingIssue.None
    };

    public void Reset()
    {
        Preview = null;
        ReconciliationPreview = null;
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



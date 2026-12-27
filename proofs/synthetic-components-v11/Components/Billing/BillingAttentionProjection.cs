namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public enum BillingAttentionKind { StaleDraft, AwaitingReview, AwaitingPreparation }

public sealed record BillingAttentionRow(AppointmentBillingDraft Draft, BillingAttentionKind Kind);

/// <summary>Read-only prioritization of fictional work, not a financial or payment balance.</summary>
public static class BillingAttentionProjection
{
    public static IReadOnlyList<BillingAttentionRow> From(AppointmentBillingDailySummary summary) =>
        Array.AsReadOnly(summary.Prepared.Where(row => row.State != AppointmentBillingReviewState.Reconciled)
            .Select(row => new BillingAttentionRow(row.Draft, Kind(row.State)))
            .Concat(summary.Eligible.Select(draft => new BillingAttentionRow(draft, BillingAttentionKind.AwaitingPreparation)))
            .OrderBy(row => row.Kind).ThenBy(row => row.Draft.Start)
            .ThenBy(row => row.Draft.AppointmentId, StringComparer.Ordinal).ToArray());

    private static BillingAttentionKind Kind(AppointmentBillingReviewState state) =>
        state == AppointmentBillingReviewState.Stale ? BillingAttentionKind.StaleDraft : BillingAttentionKind.AwaitingReview;

    public static string Label(BillingAttentionKind kind) => kind switch
    {
        BillingAttentionKind.StaleDraft => "Inspect stale draft",
        BillingAttentionKind.AwaitingReview => "Awaiting fictional review",
        BillingAttentionKind.AwaitingPreparation => "Awaiting fictional preparation",
        _ => "Unknown review state"
    };
}


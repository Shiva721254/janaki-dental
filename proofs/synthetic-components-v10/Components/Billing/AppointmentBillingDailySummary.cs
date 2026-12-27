namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public sealed record AppointmentBillingDailyRow(AppointmentBillingDraft Draft, AppointmentBillingReviewState State);

/// <summary>Exact-day illustrative appointment billing projection, never a ledger balance.</summary>
public sealed record AppointmentBillingDailySummary(DateOnly Day, IReadOnlyList<AppointmentBillingDraft> Eligible,
    IReadOnlyList<AppointmentBillingDailyRow> Prepared)
{
    public int EligibleCount => Eligible.Count;
    public int PreparedCount => Prepared.Count;
    public int ReconciledCount => Count(AppointmentBillingReviewState.Reconciled);
    public int StaleCount => Count(AppointmentBillingReviewState.Stale);
    public int NotReviewedCount => Count(AppointmentBillingReviewState.NotReviewed);
    public decimal EligibleTotal => Eligible.Sum(item => item.Total);
    public decimal PreparedTotal => Prepared.Sum(item => item.Draft.Total);
    public decimal ReconciledTotal => Total(AppointmentBillingReviewState.Reconciled);
    public decimal StaleTotal => Total(AppointmentBillingReviewState.Stale);
    public decimal NotReviewedTotal => Total(AppointmentBillingReviewState.NotReviewed);
    private int Count(AppointmentBillingReviewState state) => Prepared.Count(row => row.State == state);
    private decimal Total(AppointmentBillingReviewState state) => Prepared.Where(row => row.State == state).Sum(row => row.Draft.Total);
}

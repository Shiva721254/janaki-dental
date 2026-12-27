using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

internal static class BillingV11Checks
{
    private static DateOnly Day => AppointmentFixture.DemoDay;
    private static AppointmentBillingDraft Draft(string id, int hour) =>
        new(id, "P01", Day, new TimeOnly(hour, 0), 30, 1, new("T01", "Consultation", 500m));

    public static int Run() => PriorityOrder() + EmptyQueue() + StableOrdering();

    private static int PriorityOrder()
    {
        var eligible = Draft("E", 9);
        var stale = Draft("S", 11);
        var waiting = Draft("W", 10);
        var closed = Draft("C", 8);
        var summary = new AppointmentBillingDailySummary(Day, [eligible],
            [new(waiting, AppointmentBillingReviewState.NotReviewed), new(closed, AppointmentBillingReviewState.Reconciled), new(stale, AppointmentBillingReviewState.Stale)]);
        var queue = BillingAttentionProjection.From(summary);
        return Check(queue.Select(row => row.Draft.AppointmentId).SequenceEqual(["S", "W", "E"]), "priority and exclusion")
            + Check(summary.PreparedCount == 3 && summary.EligibleCount == 1, "projection is read-only");
    }

    private static int EmptyQueue()
    {
        var closed = Draft("C", 8);
        return Check(BillingAttentionProjection.From(new(Day, [], [])).Count == 0, "empty day")
            + Check(BillingAttentionProjection.From(new(Day, [], [new(closed, AppointmentBillingReviewState.Reconciled)])).Count == 0, "all reconciled");
    }

    private static int StableOrdering()
    {
        var summary = new AppointmentBillingDailySummary(Day, [Draft("B", 9), Draft("A", 9), Draft("C", 8)], []);
        var queue = BillingAttentionProjection.From(summary);
        return Check(queue.Select(row => row.Draft.AppointmentId).SequenceEqual(["C", "A", "B"]), "chronological and ordinal ties")
            + Check(queue.All(row => row.Kind == BillingAttentionKind.AwaitingPreparation), "correct preparation state")
            + Check(BillingAttentionProjection.Label(BillingAttentionKind.StaleDraft) == "Inspect stale draft", "explicit stale label");
    }

    private static int Check(bool condition, string description) => condition ? 1 : throw new InvalidOperationException($"Billing V11: {description}");
}


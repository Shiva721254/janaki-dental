namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

internal static class BillingV7Checks
{
    public static int Run() => CheckEmpty() + CheckReview() + CheckReopen() + CheckDiscard()
        + CheckAddInvalidation() + CheckRemoveInvalidation() + CheckResetInvalidation()
        + CheckRejectedMutations() + CheckRepositoryRevision() + CheckDecimalReview();

    private static BillingDraftService Service() => new(new BillingFixtureCatalogue(), new InMemoryBillingDraftRepository());

    private static BillingDraftService OpenReview()
    {
        var service = Service();
        service.Add("T01", 2);
        service.BeginReview();
        return service;
    }

    private static BillingDraftService CompletedReview()
    {
        var service = OpenReview();
        service.CompleteReview(Token(service));
        return service;
    }

    private static long Token(BillingDraftService service) =>
        service.ReviewState().Token ?? throw new InvalidOperationException("Missing review marker.");

    private static bool IsDraft(BillingDraftService service) =>
        service.ReviewState() is { Stage: BillingReviewStage.Draft, Preview: null, Token: null };

    private static int CheckEmpty()
    {
        var service = Service();
        return Check(IsDraft(service), "initial lifecycle draft")
            + Check(service.BeginReview() == BillingDraftIssue.EmptyDraft, "empty draft rejected")
            + Check(service.CompleteReview(1) == BillingDraftIssue.InvalidReviewTransition, "completion without review rejected")
            + Check(service.ReopenReview(1) == BillingDraftIssue.InvalidReviewTransition, "reopen without review rejected")
            + Check(IsDraft(service), "failed lifecycle retains draft");
    }

    private static int CheckReview()
    {
        var service = OpenReview();
        var token = Token(service);
        var count = Check(service.ReviewState() is { Stage: BillingReviewStage.InReview, Preview.Total: 1000m }, "draft snapshot reviewed")
            + Check(service.BeginReview() == BillingDraftIssue.InvalidReviewTransition, "duplicate begin rejected")
            + Check(service.CompleteReview(token + 1) == BillingDraftIssue.InvalidReviewTransition, "wrong token rejected");
        return count + Check(service.CompleteReview(token) == BillingDraftIssue.None, "explicit matching completion")
            + Check(service.ReviewState() is { Stage: BillingReviewStage.ReviewComplete, Preview.Total: 1000m }, "completed review preserves snapshot")
            + Check(service.CompleteReview(token) == BillingDraftIssue.InvalidReviewTransition, "old marker rejected");
    }

    private static int CheckReopen()
    {
        var service = CompletedReview();
        var token = Token(service);
        return Check(service.ReopenReview(token) == BillingDraftIssue.None, "completed review reopened")
            + Check(service.ReviewState().Stage == BillingReviewStage.InReview, "completion cleared")
            + Check(service.ReopenReview(token) == BillingDraftIssue.InvalidReviewTransition, "stale reopen refused")
            + Check(service.CompleteReview(token) == BillingDraftIssue.InvalidReviewTransition, "previous token refused after reopen")
            + Check(service.CompleteReview(Token(service)) == BillingDraftIssue.None, "new review marker can be completed");
    }

    private static int CheckDiscard()
    {
        var service = CompletedReview();
        var token = Token(service);
        return Check(service.DiscardReview(token) == BillingDraftIssue.None, "discard review")
            + Check(IsDraft(service) && service.View().Total == 1000m, "draft lines retained")
            + Check(service.BeginReview() == BillingDraftIssue.None, "fresh review after discard")
            + Check(service.DiscardReview(token) == BillingDraftIssue.InvalidReviewTransition, "discard rejects stale token");
    }

    private static int CheckAddInvalidation()
    {
        var service = CompletedReview();
        var previous = service.ReviewState();
        service.Add("T02", 1);
        return Check(IsDraft(service), "successful add invalidates completion")
            + Check(service.View().Total == 2500m, "updated draft total exact")
            + Check(previous.Preview?.Total == 1000m, "old immutable snapshot retains amount")
            + Check(service.ReopenReview(previous.Token!.Value) == BillingDraftIssue.InvalidReviewTransition, "stale completed review refused");
    }

    private static int CheckRemoveInvalidation()
    {
        var service = OpenReview();
        var token = Token(service);
        service.Remove("T01");
        return Check(IsDraft(service) && service.View().Total == 0m, "remove invalidates open preview")
            + Check(service.CompleteReview(token) == BillingDraftIssue.InvalidReviewTransition, "stale completion rejected")
            + Check(service.BeginReview() == BillingDraftIssue.EmptyDraft, "empty draft cannot be reviewed");
    }

    private static int CheckResetInvalidation()
    {
        var service = CompletedReview();
        var token = Token(service);
        service.Reset();
        return Check(IsDraft(service) && service.View().Lines.Count == 0, "reset invalidates completed mark")
            + Check(service.DiscardReview(token) == BillingDraftIssue.InvalidReviewTransition, "reset rejects stale mark");
    }

    private static int CheckRejectedMutations()
    {
        var service = CompletedReview();
        var token = Token(service);
        return Check(service.Add("T01", 10) == BillingDraftIssue.QuantityLimit, "quantity limit rejects mutation")
            + Check(service.Add(null, 1) == BillingDraftIssue.UnknownItem, "invalid item rejects mutation")
            + Check(service.Remove("T02") == BillingDraftIssue.LineNotFound, "missing line rejects mutation")
            + Check(service.ReviewState().Token == token && service.ReviewState().Stage == BillingReviewStage.ReviewComplete, "unchanged draft retains review")
            + Check(service.View().Total == 1000m, "rejected mutations leave exact total");
    }

    private static int CheckRepositoryRevision()
    {
        var repository = new InMemoryBillingDraftRepository();
        var service = new BillingDraftService(new BillingFixtureCatalogue(), repository);
        service.Add("T01", 2);
        service.BeginReview();
        var token = Token(service);
        var line = service.View().Lines.Single();
        repository.Remove("T01");
        repository.Save(line);
        return Check(IsDraft(service), "same-content repository changes invalidate review") + Check(service.CompleteReview(token) == BillingDraftIssue.InvalidReviewTransition, "repository revision blocks old mark");
    }

    private static int CheckDecimalReview()
    {
        var service = new BillingDraftService(new FractionalCatalogue(), new InMemoryBillingDraftRepository());
        service.Add("DECIMAL-DEMO", 3);
        service.BeginReview();
        service.CompleteReview(Token(service));
        return Check(service.View().Total == 0.30m, "fractional demo arithmetic exact")
            + Check(service.ReviewState() is { Stage: BillingReviewStage.ReviewComplete, Preview.Total: 0.30m }, "review snapshot uses decimal exactness");
    }

    private static int Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException($"Billing V7 proof assertion failed: {description}");
        return 1;
    }

    private sealed class FractionalCatalogue : IBillingCatalogue
    {
        public IReadOnlyList<BillingCatalogueItem> Items { get; } = [new("DECIMAL-DEMO", "Decimal test marker", 0.10m)];
        public BillingCatalogueItem? Find(string? code) => Items.SingleOrDefault(item => item.Code == code);
    }
}

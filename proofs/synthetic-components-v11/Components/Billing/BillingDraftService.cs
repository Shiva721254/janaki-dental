namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public sealed class BillingDraftService(IBillingCatalogue catalogue, IBillingDraftRepository repository) : IBillingDraftService
{
    public const int MaximumQuantity = 10;
    private BillingDraftReview review = new(BillingReviewStage.Draft, null, null);
    private long reviewRevision;
    private long nextReviewToken;

    public IReadOnlyList<BillingCatalogueItem> Catalogue => catalogue.Items;

    public BillingDraftView View() => new(repository.Snapshot());

    public BillingDraftIssue Add(string? code, int quantity)
    {
        var item = catalogue.Find(code);
        if (item is null) return BillingDraftIssue.UnknownItem;
        if (!IsValidQuantity(quantity)) return BillingDraftIssue.InvalidQuantity;
        var combined = ExistingQuantity(item.Code) + quantity;
        if (combined > MaximumQuantity) return BillingDraftIssue.QuantityLimit;
        repository.Save(new BillingDraftLine(item, combined));
        return BillingDraftIssue.None;
    }

    public BillingDraftIssue Remove(string? code) =>
        repository.Remove(code) ? BillingDraftIssue.None : BillingDraftIssue.LineNotFound;

    public void Reset() => repository.Clear();

    public BillingDraftReview ReviewState()
    {
        if (reviewRevision != repository.Revision)
            ClearReview();
        return review;
    }

    public BillingDraftIssue BeginReview()
    {
        if (ReviewState().Stage != BillingReviewStage.Draft) return BillingDraftIssue.InvalidReviewTransition;
        var current = View();
        if (current.Lines.Count == 0) return BillingDraftIssue.EmptyDraft;
        review = new(BillingReviewStage.InReview, current, ++nextReviewToken);
        reviewRevision = repository.Revision;
        return BillingDraftIssue.None;
    }

    public BillingDraftIssue CompleteReview(long token) =>
        ChangeReviewStage(token, BillingReviewStage.InReview, BillingReviewStage.ReviewComplete);

    public BillingDraftIssue ReopenReview(long token) =>
        ChangeReviewStage(token, BillingReviewStage.ReviewComplete, BillingReviewStage.InReview);

    public BillingDraftIssue DiscardReview(long token)
    {
        if (ReviewState().Token != token) return BillingDraftIssue.InvalidReviewTransition;
        ClearReview();
        return BillingDraftIssue.None;
    }

    private BillingDraftIssue ChangeReviewStage(long token, BillingReviewStage expected, BillingReviewStage target)
    {
        var current = ReviewState();
        if (current.Stage != expected || current.Token != token) return BillingDraftIssue.InvalidReviewTransition;
        review = current with { Stage = target, Token = ++nextReviewToken };
        return BillingDraftIssue.None;
    }

    private void ClearReview()
    {
        review = new(BillingReviewStage.Draft, null, null);
        reviewRevision = repository.Revision;
    }

    private static bool IsValidQuantity(int quantity) => quantity is >= 1 and <= MaximumQuantity;

    private int ExistingQuantity(string code) =>
        repository.Snapshot().SingleOrDefault(line => line.Item.Code == code)?.Quantity ?? 0;
}

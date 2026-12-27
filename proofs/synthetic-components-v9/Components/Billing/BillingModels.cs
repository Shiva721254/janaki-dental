namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public sealed record BillingCatalogueItem(string Code, string Name, decimal UnitPrice);

public sealed record BillingDraftLine(BillingCatalogueItem Item, int Quantity)
{
    public decimal Amount => Item.UnitPrice * Quantity;
}

public sealed record BillingDraftView(IReadOnlyList<BillingDraftLine> Lines)
{
    public decimal Total => Lines.Sum(line => line.Amount);
    public int ItemCount => Lines.Sum(line => line.Quantity);
}

public enum BillingDraftIssue
{
    None,
    UnknownItem,
    InvalidQuantity,
    QuantityLimit,
    LineNotFound,
    EmptyDraft,
    InvalidReviewTransition
}

public enum BillingReviewStage { Draft, InReview, ReviewComplete }

public sealed record BillingDraftReview(BillingReviewStage Stage, BillingDraftView? Preview, long? Token);

public interface IBillingCatalogue
{
    IReadOnlyList<BillingCatalogueItem> Items { get; }
    BillingCatalogueItem? Find(string? code);
}

public interface IBillingDraftRepository
{
    long Revision { get; }
    IReadOnlyList<BillingDraftLine> Snapshot();
    void Save(BillingDraftLine line);
    bool Remove(string? code);
    void Clear();
}

public interface IBillingDraftService
{
    IReadOnlyList<BillingCatalogueItem> Catalogue { get; }
    BillingDraftView View();
    BillingDraftIssue Add(string? code, int quantity);
    BillingDraftIssue Remove(string? code);
    void Reset();
    BillingDraftReview ReviewState();
    BillingDraftIssue BeginReview();
    BillingDraftIssue CompleteReview(long token);
    BillingDraftIssue ReopenReview(long token);
    BillingDraftIssue DiscardReview(long token);
}
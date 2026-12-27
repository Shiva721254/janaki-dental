namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public sealed class BillingDraftService(IBillingCatalogue catalogue, IBillingDraftRepository repository) : IBillingDraftService
{
    public const int MaximumQuantity = 10;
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

    private static bool IsValidQuantity(int quantity) => quantity is >= 1 and <= MaximumQuantity;

    private int ExistingQuantity(string code) =>
        repository.Snapshot().SingleOrDefault(line => line.Item.Code == code)?.Quantity ?? 0;
}
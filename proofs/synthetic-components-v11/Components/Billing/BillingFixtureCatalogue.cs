namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public sealed class BillingFixtureCatalogue : IBillingCatalogue
{
    public IReadOnlyList<BillingCatalogueItem> Items { get; } = Array.AsReadOnly(new[]
    {
        new BillingCatalogueItem("T01", "Consultation", 500.00m),
        new BillingCatalogueItem("T02", "Cleaning", 1500.00m),
        new BillingCatalogueItem("T03", "Filling", 2000.00m),
        new BillingCatalogueItem("T04", "Follow-up", 300.00m)
    });

    public BillingCatalogueItem? Find(string? code) =>
        Items.SingleOrDefault(item => item.Code == code);
}
namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public sealed class InMemoryBillingDraftRepository : IBillingDraftRepository
{
    private readonly Dictionary<string, BillingDraftLine> lines = new(StringComparer.Ordinal);

    public IReadOnlyList<BillingDraftLine> Snapshot() =>
        Array.AsReadOnly(lines.Values.OrderBy(line => line.Item.Code).ToArray());

    public void Save(BillingDraftLine line) => lines[line.Item.Code] = line;

    public bool Remove(string? code) => code is not null && lines.Remove(code);

    public void Clear() => lines.Clear();
}
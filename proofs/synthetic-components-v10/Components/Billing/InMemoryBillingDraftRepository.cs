namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public sealed class InMemoryBillingDraftRepository : IBillingDraftRepository
{
    private readonly Dictionary<string, BillingDraftLine> lines = new(StringComparer.Ordinal);

    public long Revision { get; private set; }

    public IReadOnlyList<BillingDraftLine> Snapshot() =>
        Array.AsReadOnly(lines.Values.OrderBy(line => line.Item.Code).ToArray());

    public void Save(BillingDraftLine line)
    {
        lines[line.Item.Code] = line;
        Revision++;
    }

    public bool Remove(string? code)
    {
        if (code is null || !lines.Remove(code)) return false;
        Revision++;
        return true;
    }

    public void Clear()
    {
        lines.Clear();
        Revision++;
    }
}

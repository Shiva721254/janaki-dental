using Janaki.Contracts;

namespace Janaki.Infrastructure.Persistence;

internal sealed class InMemoryClinicTransactionScope : IClinicTransactionScope
{
    private int _executing;

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (Interlocked.CompareExchange(ref _executing, 1, 0) != 0)
            throw new InvalidOperationException("Nested or concurrent clinic transactions are not permitted.");
        try
        {
            return await operation(cancellationToken);
        }
        finally
        {
            Interlocked.Exchange(ref _executing, 0);
        }
    }
}

internal sealed class InMemoryTreatmentCatalogueStore : ITreatmentCatalogueStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, TreatmentRecord> _byId = [];
    private readonly Dictionary<string, Guid> _idByCode = new(StringComparer.Ordinal);

    public Task<TreatmentRecord?> FindByIdAsync(Guid treatmentId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate) return Task.FromResult(_byId.GetValueOrDefault(treatmentId));
    }

    public Task<TreatmentRecord?> FindByCodeAsync(string normalizedCode, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return Task.FromResult(_idByCode.TryGetValue(normalizedCode, out var id) ? _byId.GetValueOrDefault(id) : null);
        }
    }

    public Task<IReadOnlyList<TreatmentRecord>> ListAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            IReadOnlyList<TreatmentRecord> items = _byId.Values
                .Where(t => includeInactive || t.IsActive)
                .OrderBy(t => t.Code, StringComparer.Ordinal)
                .ToArray();
            return Task.FromResult(items);
        }
    }

    public Task<TreatmentWriteOutcome> TryInsertAsync(TreatmentRecord record, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (_idByCode.ContainsKey(record.Code))
                return Task.FromResult(TreatmentWriteOutcome.DuplicateCode);
            _byId[record.TreatmentId] = record;
            _idByCode[record.Code] = record.TreatmentId;
            return Task.FromResult(TreatmentWriteOutcome.Applied);
        }
    }

    public Task<TreatmentWriteOutcome> TryUpdateCompareAndSwapAsync(
        TreatmentRecord updated,
        long expectedRowVersion,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_byId.TryGetValue(updated.TreatmentId, out var existing))
                return Task.FromResult(TreatmentWriteOutcome.NotFound);
            if (existing.RowVersion != expectedRowVersion)
                return Task.FromResult(TreatmentWriteOutcome.ConcurrencyConflict);
            _byId[updated.TreatmentId] = updated;
            return Task.FromResult(TreatmentWriteOutcome.Applied);
        }
    }
}

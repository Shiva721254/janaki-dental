using Janaki.Contracts;

namespace Janaki.Infrastructure.Persistence;

// Synthetic Access-only hosts must not provide non-transactional P03 persistence.
internal sealed class UnavailableTreatmentCatalogueStore : ITreatmentCatalogueStore
{
    private static Task<T> Required<T>() => Task.FromException<T>(new InvalidOperationException("P03 persistence requires PostgreSQL."));

    public Task<TreatmentRecord?> FindByIdAsync(Guid treatmentId, CancellationToken ct) => Required<TreatmentRecord?>();

    public Task<TreatmentRecord?> FindForBookingAsync(Guid treatmentId, CancellationToken ct) => Required<TreatmentRecord?>();

    public Task<TreatmentRecord?> FindByCodeAsync(string normalizedCode, CancellationToken ct) => Required<TreatmentRecord?>();

    public Task<IReadOnlyList<TreatmentRecord>> ListAsync(bool includeInactive, CancellationToken ct) => Required<IReadOnlyList<TreatmentRecord>>();

    public Task<TreatmentWriteOutcome> TryInsertAsync(TreatmentRecord record, CancellationToken ct) => Required<TreatmentWriteOutcome>();

    public Task<TreatmentWriteOutcome> TryUpdateCompareAndSwapAsync(TreatmentRecord updated, long expectedRowVersion, CancellationToken ct) =>
        Required<TreatmentWriteOutcome>();
}

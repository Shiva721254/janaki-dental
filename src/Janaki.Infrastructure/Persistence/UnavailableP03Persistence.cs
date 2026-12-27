using Janaki.Contracts;

namespace Janaki.Infrastructure.Persistence;

// Existing synthetic in-memory Access mode cannot silently substitute non-atomic P03 persistence.
internal sealed class UnavailableP03Persistence : IPatientRepository, IPatientAssignmentRepository, IClinicTransactionScope
{
    private static Task<T> Required<T>() => Task.FromException<T>(new InvalidOperationException("P03 persistence requires PostgreSQL."));

    public Task<PatientRecord?> FindAsync(Guid id, CancellationToken cancellationToken) => Required<PatientRecord?>();

    public Task<PatientRecord?> FindForBookingAsync(Guid id, CancellationToken cancellationToken) => Required<PatientRecord?>();
    public Task<IReadOnlyList<PatientRecord>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Required<IReadOnlyList<PatientRecord>>();

    public Task<IReadOnlyList<PatientRecord>> SearchAsync(PatientSearchCriteria criteria, IReadOnlyCollection<Guid>? assignedIds, int limit,
        CancellationToken cancellationToken) => Required<IReadOnlyList<PatientRecord>>();

    public Task<bool> TryInsertAsync(PatientRecord patient, CancellationToken cancellationToken) => Required<bool>();

    public Task<bool> TryUpdateAsync(PatientRecord patient, long expectedRowVersion, CancellationToken cancellationToken) => Required<bool>();

    public Task<IReadOnlyCollection<Guid>> GetAssignedPatientIdsAsync(Guid dentistAccountId, DateTimeOffset utcNow,
        CancellationToken cancellationToken) => Required<IReadOnlyCollection<Guid>>();

    public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken) => Required<T>();
}

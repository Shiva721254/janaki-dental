using Janaki.Contracts;

namespace Janaki.Infrastructure.Persistence;

internal sealed class InMemoryPublicRequestInboxStore : IPublicRequestInboxRepository
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, PulledPublicRequestRecord> _requests = [];

    public Task<PulledPublicRequestRecord?> FindAsync(Guid externalRequestId, CancellationToken cancellationToken) =>
        ReadLocked(() => _requests.GetValueOrDefault(externalRequestId), cancellationToken);

    public Task<IReadOnlyList<PulledPublicRequestRecord>> ListPendingAsync(CancellationToken cancellationToken) =>
        ReadLocked<IReadOnlyList<PulledPublicRequestRecord>>(() => _requests.Values
            .Where(r => string.Equals(r.Status, PulledRequestStatus.PendingReview, StringComparison.Ordinal))
            .OrderBy(r => r.PreferredDate)
            .ThenBy(r => r.SubmittedUtc)
            .ToArray(), cancellationToken);

    public Task<bool> TryInsertAsync(PulledPublicRequestRecord record, CancellationToken cancellationToken) =>
        ReadLocked(() => _requests.TryAdd(record.ExternalRequestId, record), cancellationToken);

    public Task<bool> TryUpdateStatusAsync(
        Guid externalRequestId,
        string expectedStatus,
        string newStatus,
        Guid reviewedByAccountId,
        DateTimeOffset reviewedUtc,
        string? note,
        CancellationToken cancellationToken) =>
        ReadLocked(() => ApplyStatusUpdate(externalRequestId, expectedStatus, newStatus, reviewedByAccountId, reviewedUtc, note), cancellationToken);

    private bool ApplyStatusUpdate(
        Guid id, string expectedStatus, string newStatus,
        Guid reviewedBy, DateTimeOffset reviewedUtc, string? note)
    {
        if (!_requests.TryGetValue(id, out var current)) return false;
        if (!string.Equals(current.Status, expectedStatus, StringComparison.Ordinal)) return false;
        _requests[id] = current with { Status = newStatus, ReviewedByAccountId = reviewedBy, ReviewedUtc = reviewedUtc, ReviewNote = note };
        return true;
    }

    private Task<T> ReadLocked<T>(Func<T> action, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_sync) return Task.FromResult(action());
    }
}

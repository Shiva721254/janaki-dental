using Janaki.Contracts;

namespace Janaki.Infrastructure.Persistence;

internal sealed class InMemoryRecallReminderStore : IRecallReminderRepository
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, RecallReminderRecord> _recalls = [];

    public Task<RecallReminderRecord?> FindAsync(Guid recallId, CancellationToken cancellationToken) =>
        ReadLocked(() => _recalls.GetValueOrDefault(recallId), cancellationToken);

    public Task<IReadOnlyList<RecallReminderRecord>> ListDueUpToAsync(
        DateOnly upToDate, CancellationToken cancellationToken) =>
        ReadLocked<IReadOnlyList<RecallReminderRecord>>(() => _recalls.Values
            .Where(r => string.Equals(r.Status, RecallStatus.Pending, StringComparison.Ordinal) && r.DueDate <= upToDate)
            .OrderBy(r => r.DueDate)
            .ThenBy(r => r.CreatedUtc)
            .ToArray(), cancellationToken);

    public Task<IReadOnlyList<RecallReminderRecord>> ListByPatientAsync(
        Guid patientId, CancellationToken cancellationToken) =>
        ReadLocked<IReadOnlyList<RecallReminderRecord>>(() => _recalls.Values
            .Where(r => r.PatientId == patientId)
            .OrderBy(r => r.DueDate)
            .ThenBy(r => r.CreatedUtc)
            .ToArray(), cancellationToken);

    public Task<bool> TryInsertAsync(RecallReminderRecord record, CancellationToken cancellationToken) =>
        ReadLocked(() => _recalls.TryAdd(record.RecallId, record), cancellationToken);

    public Task<bool> TryUpdateStatusAsync(
        Guid recallId,
        string newStatus,
        string? notes,
        Guid actorAccountId,
        DateTimeOffset updatedUtc,
        CancellationToken cancellationToken) =>
        ReadLocked(() => ApplyStatusUpdate(recallId, newStatus, notes, actorAccountId, updatedUtc), cancellationToken);

    private bool ApplyStatusUpdate(
        Guid recallId, string newStatus, string? notes, Guid actorAccountId, DateTimeOffset updatedUtc)
    {
        if (!_recalls.TryGetValue(recallId, out var current)) return false;
        _recalls[recallId] = current with
        {
            Status = newStatus,
            Notes = notes ?? current.Notes,
            UpdatedByAccountId = actorAccountId,
            UpdatedUtc = updatedUtc
        };
        return true;
    }

    private Task<T> ReadLocked<T>(Func<T> action, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_sync) return Task.FromResult(action());
    }
}

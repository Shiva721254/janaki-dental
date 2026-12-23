using Janaki.Contracts;

namespace Janaki.Modules.Access;

internal sealed class ActivityAuditService(
    IActivityAuditStore auditStore,
    IClinicClock clock) : IActivityAuditPort
{
    public Task RecordAsync(
        Guid? actorAccountId,
        string action,
        string resourceType,
        string resourceId,
        string outcome,
        CancellationToken cancellationToken)
    {
        var entry = new ActivityAuditEntry(
            Guid.NewGuid(),
            clock.UtcNow,
            actorAccountId,
            actorAccountId,
            action,
            resourceType,
            resourceId,
            outcome);
        return auditStore.AppendAsync(entry, cancellationToken);
    }

    public Task<IReadOnlyList<ActivityAuditEntry>> GetRecentAsync(int limit, CancellationToken cancellationToken)
    {
        var bounded = Math.Clamp(limit, 1, 200);
        return auditStore.ListRecentAsync(bounded, cancellationToken);
    }
}

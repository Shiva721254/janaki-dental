using Janaki.Contracts;

namespace Janaki.Clinic.Client.Offline;

public sealed record ReadCacheEntryMetadata(string EntryId, Guid OwnerAccountId, DateTimeOffset CachedUtc);

public sealed record SealedOutboxEntryMetadata(Guid OperationId, Guid AuthorAccountId, DateTimeOffset CreatedUtc, bool IsSynced);

public sealed record RetentionSweepResult(
    int PurgedReadCacheCount,
    int PreservedUnsyncedOutboxCount,
    bool HasExpiredUnsyncedOutbox,
    bool NewOfflineWritesBlocked,
    string? BannerMessage);

public interface IOfflineReadCacheStore
{
    Task<IReadOnlyList<ReadCacheEntryMetadata>> ListMetadataAsync(CancellationToken cancellationToken);

    Task<int> PurgeByIdsAsync(IReadOnlyCollection<string> entryIds, CancellationToken cancellationToken);
}

public interface IOfflineSealedOutboxStore
{
    Task<IReadOnlyList<SealedOutboxEntryMetadata>> ListUnsyncedMetadataAsync(CancellationToken cancellationToken);
}

public interface IOfflineRetentionCoordinator
{
    Task<RetentionSweepResult> RunRetentionSweepAsync(CancellationToken cancellationToken);
}

public sealed class OfflineRetentionCoordinator(
    IOfflineReadCacheStore readCacheStore,
    IOfflineSealedOutboxStore outboxStore,
    IOfflineSecurityPolicyEvaluator policy,
    IOfflineWebLockCoordinator webLocks,
    IClinicClock clock) : IOfflineRetentionCoordinator
{
    public const string ExpiredOutboxBanner = "Sync Required — Offline Window Expired";

    public Task<RetentionSweepResult> RunRetentionSweepAsync(CancellationToken cancellationToken) =>
        webLocks.ExecuteExclusiveAsync(OfflineSessionCoordinator.OfflineMutexName, ExecuteSweepAsync, cancellationToken);

    private async Task<RetentionSweepResult> ExecuteSweepAsync(CancellationToken ct)
    {
        var nowUtc = clock.UtcNow;
        var expiredIds = await FindExpiredReadCacheIdsAsync(nowUtc, ct);
        var purgedCount = expiredIds.Length == 0 ? 0 : await readCacheStore.PurgeByIdsAsync(expiredIds, ct);
        var unsynced = await outboxStore.ListUnsyncedMetadataAsync(ct);
        var hasExpiredOutbox = unsynced.Any(e => !e.IsSynced && policy.IsOutboxEntryPastRetentionWindow(e.CreatedUtc, nowUtc));
        var banner = hasExpiredOutbox ? ExpiredOutboxBanner : null;
        return new RetentionSweepResult(purgedCount, unsynced.Count(e => !e.IsSynced), hasExpiredOutbox, hasExpiredOutbox, banner);
    }

    private async Task<string[]> FindExpiredReadCacheIdsAsync(DateTimeOffset nowUtc, CancellationToken ct)
    {
        var entries = await readCacheStore.ListMetadataAsync(ct);
        return entries
            .Where(e => policy.IsReadCacheEntryExpired(e.CachedUtc, nowUtc))
            .Select(e => e.EntryId)
            .ToArray();
    }
}

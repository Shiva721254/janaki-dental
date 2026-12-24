namespace Janaki.Contracts;

public sealed record SyncOperationBinding(Guid OperationId, Guid ActorAccountId, string DeviceId, byte[] PayloadHash)
{
    public override string ToString() => "SyncOperationBinding { [REDACTED] }";
}

public sealed record SyncOperationLogEntry(SyncOperationBinding Binding, Guid ReceiptId, SignedSyncReceipt Receipt);

public enum SyncReplayStatus
{
    Missing,
    ExactMatch,
    IdentityMismatch,
    PayloadHashMismatch
}

public sealed record SyncReplayResult(SyncReplayStatus Status, SignedSyncReceipt? Receipt = null);

// Server-internal persistence boundary. Call only after live authorization, inside one clinic transaction.
public interface ISyncOperationLogStore
{
    Task AcquireOperationLockAsync(Guid operationId, CancellationToken cancellationToken);

    // Acquires a transaction-duration lock for the operation ID, including when no row exists.
    Task<SyncReplayResult> ReadForReplayAsync(SyncOperationBinding binding, CancellationToken cancellationToken);

    Task AppendAsync(SyncOperationLogEntry entry, CancellationToken cancellationToken);
}

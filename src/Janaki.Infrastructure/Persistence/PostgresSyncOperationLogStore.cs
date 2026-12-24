using System.Security.Cryptography;
using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresSyncOperationLogStore(PostgresClinicTransactionScope scope) : ISyncOperationLogStore
{
    private const string LockSql = "SELECT pg_advisory_xact_lock(hashtextextended(CAST(@id AS text), 4867139));";
    private const string ReadSql = """
        SELECT actor_account_id, device_id, payload_hash, receipt_payload, receipt_signature
        FROM access.sync_operation_log WHERE operation_id=@id;
        """;
    private const string InsertSql = """
        INSERT INTO access.sync_operation_log (operation_id, actor_account_id, device_id, payload_hash, sync_receipt_id, receipt_payload, receipt_signature)
        VALUES (@id, @actor, @device, @hash, @receipt, @payload, @signature);
        """;

    public async Task<SyncReplayResult> ReadForReplayAsync(SyncOperationBinding binding, CancellationToken ct)
    {
        Validate(binding);
        await AcquireOperationLockAsync(binding.OperationId, ct);
        await using var cmd = scope.CreateRequiredCommand(ReadSql);
        cmd.Parameters.AddWithValue("id", binding.OperationId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Compare(reader, binding) : new(SyncReplayStatus.Missing);
    }

    public async Task AppendAsync(SyncOperationLogEntry entry, CancellationToken ct)
    {
        Validate(entry.Binding);
        await AcquireOperationLockAsync(entry.Binding.OperationId, ct);
        await using var cmd = scope.CreateRequiredCommand(InsertSql);
        AddParameters(cmd, entry);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task AcquireOperationLockAsync(Guid id, CancellationToken ct)
    {
        // The one-bigint lock namespace is disjoint from the appointment two-int lock.
        if (id == Guid.Empty) throw new ArgumentException("Invalid synchronization operation ID.");
        await using var cmd = scope.CreateRequiredCommand(LockSql);
        cmd.Parameters.AddWithValue("id", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static SyncReplayResult Compare(NpgsqlDataReader reader, SyncOperationBinding binding)
    {
        if (reader.GetGuid(0) != binding.ActorAccountId || !string.Equals(reader.GetString(1), binding.DeviceId, StringComparison.Ordinal))
            return new(SyncReplayStatus.IdentityMismatch);
        if (!CryptographicOperations.FixedTimeEquals(reader.GetFieldValue<byte[]>(2), binding.PayloadHash))
            return new(SyncReplayStatus.PayloadHashMismatch);
        return new(SyncReplayStatus.ExactMatch, new(reader.GetString(3), reader.GetString(4)));
    }

    private static void AddParameters(NpgsqlCommand cmd, SyncOperationLogEntry entry)
    {
        cmd.Parameters.AddWithValue("id", entry.Binding.OperationId);
        cmd.Parameters.AddWithValue("actor", entry.Binding.ActorAccountId);
        cmd.Parameters.AddWithValue("device", entry.Binding.DeviceId);
        cmd.Parameters.AddWithValue("hash", entry.Binding.PayloadHash);
        cmd.Parameters.AddWithValue("receipt", entry.ReceiptId);
        cmd.Parameters.AddWithValue("payload", entry.Receipt.Payload);
        cmd.Parameters.AddWithValue("signature", entry.Receipt.Signature);
    }

    private static void Validate(SyncOperationBinding binding)
    {
        if (binding.OperationId == Guid.Empty || binding.ActorAccountId == Guid.Empty || string.IsNullOrWhiteSpace(binding.DeviceId) || binding.PayloadHash.Length != 32)
            throw new ArgumentException("Invalid synchronization operation binding.");
    }
}

internal sealed class UnavailableSyncOperationLogStore : ISyncOperationLogStore
{
    public Task AcquireOperationLockAsync(Guid operationId, CancellationToken ct) =>
        Task.FromException(new InvalidOperationException("Synchronization persistence requires PostgreSQL."));

    public Task<SyncReplayResult> ReadForReplayAsync(SyncOperationBinding binding, CancellationToken ct) =>
        Task.FromException<SyncReplayResult>(new InvalidOperationException("Synchronization persistence requires PostgreSQL."));

    public Task AppendAsync(SyncOperationLogEntry entry, CancellationToken ct) =>
        Task.FromException(new InvalidOperationException("Synchronization persistence requires PostgreSQL."));
}

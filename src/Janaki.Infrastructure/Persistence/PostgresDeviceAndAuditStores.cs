using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresDeviceStore(NpgsqlDataSource dataSource) : IDeviceStore
{
    private const string SelectColumns = "device_id, label, credential_hash, credential_version, is_shared_workstation, is_blocked, last_contact_utc";

    private const string InsertOnlySql = """
        INSERT INTO access.registered_device (device_id, label, credential_hash, credential_version, is_shared_workstation, is_blocked, last_contact_utc)
        VALUES (@id, @l, @ch, @v, @s, @b, @c)
        ON CONFLICT (device_id) DO NOTHING;
        """;

    private const string ReactivateSql = """
        UPDATE access.registered_device
        SET is_blocked = FALSE, credential_hash = @ch, credential_version = credential_version + 1, last_contact_utc = @c
        WHERE device_id = @id;
        """;

    public async Task<RegisteredDeviceRecord?> FindByIdAsync(string deviceId, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand($"SELECT {SelectColumns} FROM access.registered_device WHERE device_id = @id;");
        cmd.Parameters.AddWithValue("id", deviceId);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapDevice(reader) : null;
    }

    public async Task<bool> TryCreateAsync(RegisteredDeviceRecord device, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand(InsertOnlySql);
        AddDeviceParams(cmd, device);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public async Task SetBlockedAsync(string deviceId, bool isBlocked, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand("UPDATE access.registered_device SET is_blocked = @b WHERE device_id = @id;");
        cmd.Parameters.AddWithValue("id", deviceId);
        cmd.Parameters.AddWithValue("b", isBlocked);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task ReactivateWithNewCredentialAsync(string deviceId, string newCredentialHash, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        await using var conn = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken);
        await UpdateDeviceForReactivationAsync(conn, tx, deviceId, newCredentialHash, nowUtc, cancellationToken);
        await RevokeDeviceSessionsAsync(conn, tx, deviceId, nowUtc, cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RegisteredDeviceRecord>> ListAsync(CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand($"SELECT {SelectColumns} FROM access.registered_device ORDER BY device_id;");
        var list = new List<RegisteredDeviceRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) list.Add(MapDevice(reader));
        return list;
    }

    private static async Task UpdateDeviceForReactivationAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string deviceId, string hash, DateTimeOffset now, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(ReactivateSql, conn, tx);
        cmd.Parameters.AddWithValue("id", deviceId);
        cmd.Parameters.AddWithValue("ch", hash);
        cmd.Parameters.AddWithValue("c", now);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task RevokeDeviceSessionsAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string deviceId, DateTimeOffset now, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("UPDATE access.session SET revoked_utc = @r WHERE device_id = @id AND revoked_utc IS NULL;", conn, tx);
        cmd.Parameters.AddWithValue("id", deviceId);
        cmd.Parameters.AddWithValue("r", now);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static void AddDeviceParams(NpgsqlCommand cmd, RegisteredDeviceRecord d)
    {
        cmd.Parameters.AddWithValue("id", d.DeviceId);
        cmd.Parameters.AddWithValue("l", d.Label);
        cmd.Parameters.AddWithValue("ch", d.CredentialHash);
        cmd.Parameters.AddWithValue("v", d.CredentialVersion);
        cmd.Parameters.AddWithValue("s", d.IsSharedWorkstation);
        cmd.Parameters.AddWithValue("b", d.IsBlocked);
        cmd.Parameters.AddWithValue("c", d.LastContactUtc);
    }

    private static RegisteredDeviceRecord MapDevice(NpgsqlDataReader r) =>
        new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt32(3), r.GetBoolean(4), r.GetBoolean(5), r.GetFieldValue<DateTimeOffset>(6));
}

internal sealed class PostgresActivityAuditStore(PostgresClinicTransactionScope transactionScope) : IActivityAuditStore
{
    private const string InsertSql = """
        INSERT INTO access.activity (activity_id, occurred_utc, actor_account_id, transmitting_account_id, action, resource_type, resource_id, outcome)
        VALUES (@id, @o, @a, @t, @act, @rt, @ri, @out);
        """;

    private const string SelectRecentSql = """
        SELECT activity_id, occurred_utc, actor_account_id, transmitting_account_id, action, resource_type, resource_id, outcome
        FROM access.activity ORDER BY occurred_utc DESC LIMIT @lim;
        """;

    public async Task AppendAsync(ActivityAuditEntry entry, CancellationToken cancellationToken)
    {
        await using var cmd = transactionScope.CreateCommand(InsertSql);
        AddAuditParams(cmd, entry);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ActivityAuditEntry>> ListRecentAsync(int limit, CancellationToken cancellationToken)
    {
        await using var cmd = transactionScope.CreateCommand(SelectRecentSql);
        cmd.Parameters.AddWithValue("lim", limit);
        var list = new List<ActivityAuditEntry>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) list.Add(MapAudit(reader));
        return list;
    }

    private static void AddAuditParams(NpgsqlCommand cmd, ActivityAuditEntry e)
    {
        cmd.Parameters.AddWithValue("id", e.ActivityId);
        cmd.Parameters.AddWithValue("o", e.OccurredUtc);
        cmd.Parameters.AddWithValue("a", (object?)e.ActorAccountId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("t", (object?)e.TransmittingAccountId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("act", e.Action);
        cmd.Parameters.AddWithValue("rt", e.ResourceType);
        cmd.Parameters.AddWithValue("ri", e.ResourceId);
        cmd.Parameters.AddWithValue("out", e.Outcome);
    }

    private static ActivityAuditEntry MapAudit(NpgsqlDataReader r) =>
        new(
            r.GetGuid(0), r.GetFieldValue<DateTimeOffset>(1),
            r.IsDBNull(2) ? null : r.GetGuid(2),
            r.IsDBNull(3) ? null : r.GetGuid(3),
            r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7));
}

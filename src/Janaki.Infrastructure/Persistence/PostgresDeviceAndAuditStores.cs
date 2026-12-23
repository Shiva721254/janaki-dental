using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresDeviceStore(NpgsqlDataSource dataSource) : IDeviceStore
{
    public async Task<RegisteredDeviceRecord?> FindByIdAsync(string deviceId, CancellationToken cancellationToken)
    {
        const string sql = "SELECT device_id, label, is_shared_workstation, is_blocked, last_contact_utc FROM access.registered_device WHERE device_id = @id;";
        await using var cmd = dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("id", deviceId);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapDevice(reader) : null;
    }

    public async Task UpsertAsync(RegisteredDeviceRecord device, CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO access.registered_device (device_id, label, is_shared_workstation, is_blocked, last_contact_utc)
            VALUES (@id, @l, @s, @b, @c)
            ON CONFLICT (device_id) DO UPDATE SET label = @l, is_shared_workstation = @s, is_blocked = @b, last_contact_utc = @c;
            """;
        await using var cmd = dataSource.CreateCommand(sql);
        AddDeviceParams(cmd, device);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task SetBlockedAsync(string deviceId, bool isBlocked, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand("UPDATE access.registered_device SET is_blocked = @b WHERE device_id = @id;");
        cmd.Parameters.AddWithValue("id", deviceId);
        cmd.Parameters.AddWithValue("b", isBlocked);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RegisteredDeviceRecord>> ListAsync(CancellationToken cancellationToken)
    {
        const string sql = "SELECT device_id, label, is_shared_workstation, is_blocked, last_contact_utc FROM access.registered_device ORDER BY device_id;";
        await using var cmd = dataSource.CreateCommand(sql);
        var list = new List<RegisteredDeviceRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(MapDevice(reader));
        }
        return list;
    }

    private static void AddDeviceParams(NpgsqlCommand cmd, RegisteredDeviceRecord d)
    {
        cmd.Parameters.AddWithValue("id", d.DeviceId);
        cmd.Parameters.AddWithValue("l", d.Label);
        cmd.Parameters.AddWithValue("s", d.IsSharedWorkstation);
        cmd.Parameters.AddWithValue("b", d.IsBlocked);
        cmd.Parameters.AddWithValue("c", d.LastContactUtc);
    }

    private static RegisteredDeviceRecord MapDevice(NpgsqlDataReader r) =>
        new(r.GetString(0), r.GetString(1), r.GetBoolean(2), r.GetBoolean(3), r.GetFieldValue<DateTimeOffset>(4));
}

internal sealed class PostgresActivityAuditStore(NpgsqlDataSource dataSource) : IActivityAuditStore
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
        await using var cmd = dataSource.CreateCommand(InsertSql);
        AddAuditParams(cmd, entry);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ActivityAuditEntry>> ListRecentAsync(int limit, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand(SelectRecentSql);
        cmd.Parameters.AddWithValue("lim", limit);
        var list = new List<ActivityAuditEntry>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(MapAudit(reader));
        }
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

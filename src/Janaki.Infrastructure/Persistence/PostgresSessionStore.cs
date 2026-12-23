using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresSessionStore(NpgsqlDataSource dataSource) : ISessionStore
{
    public async Task CreateAsync(SessionRecord session, CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO access.session (session_id, token_hash, account_id, device_id, issued_utc, last_seen_utc, expires_utc, revoked_utc, mfa_verified_utc)
            VALUES (@id, @h, @a, @d, @i, @ls, @e, @r, @m);
            """;
        await using var cmd = dataSource.CreateCommand(sql);
        AddSessionParams(cmd, session);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<SessionRecord?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT session_id, token_hash, account_id, device_id, issued_utc, last_seen_utc, expires_utc, revoked_utc, mfa_verified_utc
            FROM access.session WHERE token_hash = @h;
            """;
        await using var cmd = dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("h", tokenHash);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapSession(reader) : null;
    }

    public async Task TouchAsync(Guid sessionId, DateTimeOffset lastSeenUtc, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand("UPDATE access.session SET last_seen_utc = @ls WHERE session_id = @id;");
        cmd.Parameters.AddWithValue("id", sessionId);
        cmd.Parameters.AddWithValue("ls", lastSeenUtc);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public Task RevokeByIdAsync(Guid sessionId, DateTimeOffset revokedUtc, CancellationToken cancellationToken) =>
        RevokeWhereAsync("session_id = @val", sessionId, revokedUtc, cancellationToken);

    public Task RevokeByAccountAsync(Guid accountId, DateTimeOffset revokedUtc, CancellationToken cancellationToken) =>
        RevokeWhereAsync("account_id = @val AND revoked_utc IS NULL", accountId, revokedUtc, cancellationToken);

    public Task RevokeByDeviceAsync(string deviceId, DateTimeOffset revokedUtc, CancellationToken cancellationToken) =>
        RevokeWhereAsync("device_id = @val AND revoked_utc IS NULL", deviceId, revokedUtc, cancellationToken);

    private async Task RevokeWhereAsync(string whereClause, object value, DateTimeOffset revokedUtc, CancellationToken ct)
    {
        await using var cmd = dataSource.CreateCommand($"UPDATE access.session SET revoked_utc = @r WHERE {whereClause};");
        cmd.Parameters.AddWithValue("r", revokedUtc);
        cmd.Parameters.AddWithValue("val", value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static void AddSessionParams(NpgsqlCommand cmd, SessionRecord s)
    {
        cmd.Parameters.AddWithValue("id", s.SessionId);
        cmd.Parameters.AddWithValue("h", s.TokenHash);
        cmd.Parameters.AddWithValue("a", s.AccountId);
        cmd.Parameters.AddWithValue("d", s.DeviceId);
        cmd.Parameters.AddWithValue("i", s.IssuedUtc);
        cmd.Parameters.AddWithValue("ls", s.LastSeenUtc);
        cmd.Parameters.AddWithValue("e", s.ExpiresUtc);
        cmd.Parameters.AddWithValue("r", (object?)s.RevokedUtc ?? DBNull.Value);
        cmd.Parameters.AddWithValue("m", s.MfaVerifiedUtc);
    }

    private static SessionRecord MapSession(NpgsqlDataReader r) =>
        new(
            r.GetGuid(0), r.GetString(1), r.GetGuid(2), r.GetString(3),
            r.GetFieldValue<DateTimeOffset>(4), r.GetFieldValue<DateTimeOffset>(5),
            r.GetFieldValue<DateTimeOffset>(6),
            r.IsDBNull(7) ? null : r.GetFieldValue<DateTimeOffset>(7),
            r.GetFieldValue<DateTimeOffset>(8));
}

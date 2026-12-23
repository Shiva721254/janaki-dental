using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresSessionStore(NpgsqlDataSource dataSource) : ISessionStore
{
    private const string AtomicInsertSql = """
        INSERT INTO access.session (session_id, token_hash, account_id, account_security_stamp, device_id, device_credential_version, issued_utc, last_seen_utc, expires_utc, revoked_utc, mfa_verified_utc)
        SELECT @id, @h, @a, @s, @d, @dv, @i, @ls, @e, @r, @m
        FROM access.staff_account a
        INNER JOIN access.registered_device d ON d.device_id = @d
        WHERE a.account_id = @a AND a.is_active = TRUE AND a.security_stamp = @s
          AND d.is_blocked = FALSE AND d.credential_version = @dv;
        """;

    private const string SelectByHashSql = """
        SELECT session_id, token_hash, account_id, account_security_stamp, device_id, device_credential_version, issued_utc, last_seen_utc, expires_utc, revoked_utc, mfa_verified_utc
        FROM access.session WHERE token_hash = @h;
        """;

    public async Task<bool> TryCreateIfAccountValidAsync(SessionRecord session, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand(AtomicInsertSql);
        AddSessionParams(cmd, session);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public async Task<SessionRecord?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand(SelectByHashSql);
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
        RevokeWhereAsync("session_id = @val AND revoked_utc IS NULL", sessionId, revokedUtc, cancellationToken);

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
        cmd.Parameters.AddWithValue("s", s.AccountSecurityStamp);
        cmd.Parameters.AddWithValue("d", s.DeviceId);
        cmd.Parameters.AddWithValue("dv", s.DeviceCredentialVersion);
        AddSessionTimeParams(cmd, s);
    }

    private static void AddSessionTimeParams(NpgsqlCommand cmd, SessionRecord s)
    {
        cmd.Parameters.AddWithValue("i", s.IssuedUtc);
        cmd.Parameters.AddWithValue("ls", s.LastSeenUtc);
        cmd.Parameters.AddWithValue("e", s.ExpiresUtc);
        cmd.Parameters.AddWithValue("r", (object?)s.RevokedUtc ?? DBNull.Value);
        cmd.Parameters.AddWithValue("m", s.MfaVerifiedUtc);
    }

    private static SessionRecord MapSession(NpgsqlDataReader r) =>
        new(
            r.GetGuid(0), r.GetString(1), r.GetGuid(2), r.GetString(3), r.GetString(4), r.GetInt32(5),
            r.GetFieldValue<DateTimeOffset>(6), r.GetFieldValue<DateTimeOffset>(7),
            r.GetFieldValue<DateTimeOffset>(8),
            r.IsDBNull(9) ? null : r.GetFieldValue<DateTimeOffset>(9),
            r.GetFieldValue<DateTimeOffset>(10));
}

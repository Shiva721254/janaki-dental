using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresStaffAccountStore(NpgsqlDataSource dataSource) : IStaffAccountStore
{
    public Task<StaffAccountRecord?> FindByUsernameAsync(string username, CancellationToken cancellationToken) =>
        FindSingleAsync("WHERE username = @val", username, cancellationToken);

    public Task<StaffAccountRecord?> FindByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
        FindSingleAsync("WHERE account_id = @val", accountId, cancellationToken);

    public async Task CreateAsync(StaffAccountRecord account, CancellationToken cancellationToken)
    {
        await using var conn = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken);
        await InsertAccountRowAsync(conn, tx, account, cancellationToken);
        await InsertRolesAsync(conn, tx, account.AccountId, account.Roles, cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task UpdateAsync(StaffAccountRecord account, CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE access.staff_account
            SET display_name = @d, password_hash = @p, security_stamp = @s,
                totp_secret_base32 = @t, is_active = @a, failed_login_count = @f, lockout_end_utc = @l
            WHERE account_id = @id;
            """;
        await using var cmd = dataSource.CreateCommand(sql);
        AddUpdateParams(cmd, account);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task ReplaceRolesAsync(Guid accountId, IReadOnlyCollection<ClinicRole> roles, CancellationToken cancellationToken)
    {
        await using var conn = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken);
        await using (var del = new NpgsqlCommand("DELETE FROM access.staff_role WHERE account_id = @id;", conn, tx))
        {
            del.Parameters.AddWithValue("id", accountId);
            await del.ExecuteNonQueryAsync(cancellationToken);
        }
        await InsertRolesAsync(conn, tx, accountId, roles, cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task SaveRecoveryCodesAsync(Guid accountId, IReadOnlyCollection<RecoveryCodeRecord> codes, CancellationToken cancellationToken)
    {
        await using var conn = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken);
        foreach (var code in codes)
        {
            await InsertRecoveryCodeAsync(conn, tx, code, cancellationToken);
        }
        await tx.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RecoveryCodeRecord>> GetUnusedRecoveryCodesAsync(Guid accountId, CancellationToken cancellationToken)
    {
        const string sql = "SELECT code_id, account_id, code_hash, used_utc FROM access.recovery_code WHERE account_id = @id AND used_utc IS NULL;";
        await using var cmd = dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("id", accountId);
        return await ReadRecoveryCodesAsync(cmd, cancellationToken);
    }

    public async Task MarkRecoveryCodeUsedAsync(Guid codeId, DateTimeOffset usedUtc, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand("UPDATE access.recovery_code SET used_utc = @u WHERE code_id = @id;");
        cmd.Parameters.AddWithValue("id", codeId);
        cmd.Parameters.AddWithValue("u", usedUtc);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<StaffAccountRecord?> FindSingleAsync(string whereClause, object value, CancellationToken cancellationToken)
    {
        var sql = $"SELECT account_id, username, display_name, password_hash, security_stamp, totp_secret_base32, is_active, failed_login_count, lockout_end_utc FROM access.staff_account {whereClause};";
        await using var cmd = dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("val", value);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;
        var accountId = reader.GetGuid(0);
        var roles = await LoadRolesAsync(accountId, cancellationToken);
        return MapAccount(reader, roles);
    }

    private async Task<ClinicRole[]> LoadRolesAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand("SELECT role_name FROM access.staff_role WHERE account_id = @id;");
        cmd.Parameters.AddWithValue("id", accountId);
        var roles = new List<ClinicRole>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            roles.Add(Enum.Parse<ClinicRole>(reader.GetString(0), ignoreCase: false));
        }
        return roles.ToArray();
    }

    private static async Task InsertAccountRowAsync(NpgsqlConnection conn, NpgsqlTransaction tx, StaffAccountRecord a, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO access.staff_account (account_id, username, display_name, password_hash, security_stamp, totp_secret_base32, is_active, failed_login_count, lockout_end_utc)
            VALUES (@id, @u, @d, @p, @s, @t, @a, @f, @l);
            """;
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        AddInsertParams(cmd, a);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertRolesAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid accountId, IReadOnlyCollection<ClinicRole> roles, CancellationToken ct)
    {
        foreach (var role in roles)
        {
            await using var cmd = new NpgsqlCommand("INSERT INTO access.staff_role (account_id, role_name) VALUES (@id, @r);", conn, tx);
            cmd.Parameters.AddWithValue("id", accountId);
            cmd.Parameters.AddWithValue("r", role.ToString());
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task InsertRecoveryCodeAsync(NpgsqlConnection conn, NpgsqlTransaction tx, RecoveryCodeRecord c, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("INSERT INTO access.recovery_code (code_id, account_id, code_hash, used_utc) VALUES (@id, @a, @h, NULL);", conn, tx);
        cmd.Parameters.AddWithValue("id", c.CodeId);
        cmd.Parameters.AddWithValue("a", c.AccountId);
        cmd.Parameters.AddWithValue("h", c.CodeHash);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<IReadOnlyList<RecoveryCodeRecord>> ReadRecoveryCodesAsync(NpgsqlCommand cmd, CancellationToken ct)
    {
        var list = new List<RecoveryCodeRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new RecoveryCodeRecord(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3)));
        }
        return list;
    }

    private static void AddInsertParams(NpgsqlCommand cmd, StaffAccountRecord a)
    {
        cmd.Parameters.AddWithValue("u", a.Username);
        AddUpdateParams(cmd, a);
    }

    private static void AddUpdateParams(NpgsqlCommand cmd, StaffAccountRecord a)
    {
        cmd.Parameters.AddWithValue("id", a.AccountId);
        cmd.Parameters.AddWithValue("d", a.DisplayName);
        cmd.Parameters.AddWithValue("p", a.PasswordHash);
        cmd.Parameters.AddWithValue("s", a.SecurityStamp);
        cmd.Parameters.AddWithValue("t", a.TotpSecretBase32);
        cmd.Parameters.AddWithValue("a", a.IsActive);
        cmd.Parameters.AddWithValue("f", a.FailedLoginCount);
        cmd.Parameters.AddWithValue("l", (object?)a.LockoutEndUtc ?? DBNull.Value);
    }

    private static StaffAccountRecord MapAccount(NpgsqlDataReader r, ClinicRole[] roles) =>
        new(
            r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
            r.GetString(5), r.GetBoolean(6), r.GetInt32(7),
            r.IsDBNull(8) ? null : r.GetFieldValue<DateTimeOffset>(8), roles);
}

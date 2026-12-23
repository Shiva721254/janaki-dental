using System.Globalization;
using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresStaffAccountStore(NpgsqlDataSource dataSource) : IStaffAccountStore
{
    private const string SelectColumns =
        "account_id, username, display_name, password_hash, security_stamp, totp_secret_protected, last_totp_step, is_active, failed_login_count, lockout_end_utc";

    public async Task<int> CountAsync(CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand("SELECT COUNT(*) FROM access.staff_account;");
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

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

    private const string RecordFailedSql = """
        UPDATE access.staff_account
        SET failed_login_count = failed_login_count + 1,
            lockout_end_utc = CASE WHEN failed_login_count + 1 >= @max THEN @lockout ELSE lockout_end_utc END
        WHERE account_id = @id
        RETURNING failed_login_count, lockout_end_utc;
        """;

    public async Task<FailedAttemptOutcome> RecordFailedAttemptAsync(
        Guid accountId, int maxAttempts, DateTimeOffset lockoutUntilUtc, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand(RecordFailedSql);
        cmd.Parameters.AddWithValue("id", accountId);
        cmd.Parameters.AddWithValue("max", maxAttempts);
        cmd.Parameters.AddWithValue("lockout", lockoutUntilUtc);
        return await ReadFailedOutcomeAsync(cmd, cancellationToken);
    }

    public async Task ResetFailedAttemptsAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand("UPDATE access.staff_account SET failed_login_count = 0, lockout_end_utc = NULL WHERE account_id = @id;");
        cmd.Parameters.AddWithValue("id", accountId);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> TryConsumeTotpStepAsync(Guid accountId, long matchedStep, CancellationToken cancellationToken)
    {
        const string sql = "UPDATE access.staff_account SET last_totp_step = @step WHERE account_id = @id AND last_totp_step < @step;";
        await using var cmd = dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("id", accountId);
        cmd.Parameters.AddWithValue("step", matchedStep);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public Task DeactivateAsync(Guid accountId, string newSecurityStamp, CancellationToken cancellationToken) =>
        ExecuteStampUpdateAsync("UPDATE access.staff_account SET is_active = FALSE, security_stamp = @s WHERE account_id = @id;", accountId, newSecurityStamp, null, cancellationToken);

    public Task UpdatePasswordAsync(Guid accountId, string newPasswordHash, string newSecurityStamp, CancellationToken cancellationToken) =>
        ExecuteStampUpdateAsync("UPDATE access.staff_account SET password_hash = @v, security_stamp = @s, failed_login_count = 0, lockout_end_utc = NULL WHERE account_id = @id;", accountId, newSecurityStamp, newPasswordHash, cancellationToken);

    public Task UpdateTotpSecretAsync(Guid accountId, string newProtectedSecret, string newSecurityStamp, CancellationToken cancellationToken) =>
        ExecuteStampUpdateAsync("UPDATE access.staff_account SET totp_secret_protected = @v, last_totp_step = -1, security_stamp = @s WHERE account_id = @id;", accountId, newSecurityStamp, newProtectedSecret, cancellationToken);

    public async Task ReplaceRolesAsync(Guid accountId, IReadOnlyCollection<ClinicRole> roles, string newSecurityStamp, CancellationToken cancellationToken)
    {
        await using var conn = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken);
        await ExecuteInTxAsync(conn, tx, "DELETE FROM access.staff_role WHERE account_id = @id;", accountId, null, cancellationToken);
        await InsertRolesAsync(conn, tx, accountId, roles, cancellationToken);
        await ExecuteInTxAsync(conn, tx, "UPDATE access.staff_account SET security_stamp = @s WHERE account_id = @id;", accountId, newSecurityStamp, cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task ReplaceRecoveryCodesAsync(Guid accountId, IReadOnlyCollection<RecoveryCodeRecord> codes, CancellationToken cancellationToken)
    {
        await using var conn = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken);
        await ExecuteInTxAsync(conn, tx, "DELETE FROM access.recovery_code WHERE account_id = @id;", accountId, null, cancellationToken);
        foreach (var code in codes) await InsertRecoveryCodeAsync(conn, tx, code, cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task<bool> TryConsumeRecoveryCodeAsync(Guid accountId, string codeHash, DateTimeOffset usedUtc, CancellationToken cancellationToken)
    {
        const string sql = "UPDATE access.recovery_code SET used_utc = @u WHERE account_id = @id AND code_hash = @h AND used_utc IS NULL;";
        await using var cmd = dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("id", accountId);
        cmd.Parameters.AddWithValue("h", codeHash);
        cmd.Parameters.AddWithValue("u", usedUtc);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    private async Task ExecuteStampUpdateAsync(string sql, Guid accountId, string stamp, string? val, CancellationToken ct)
    {
        await using var cmd = dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("id", accountId);
        cmd.Parameters.AddWithValue("s", stamp);
        if (val is not null) cmd.Parameters.AddWithValue("v", val);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task ExecuteInTxAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string sql, Guid id, string? stamp, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("id", id);
        if (stamp is not null) cmd.Parameters.AddWithValue("s", stamp);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private async Task<StaffAccountRecord?> FindSingleAsync(string whereClause, object value, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand($"SELECT {SelectColumns} FROM access.staff_account {whereClause};");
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
        while (await reader.ReadAsync(cancellationToken)) roles.Add(Enum.Parse<ClinicRole>(reader.GetString(0), false));
        return roles.ToArray();
    }

    private static async Task<FailedAttemptOutcome> ReadFailedOutcomeAsync(NpgsqlCommand cmd, CancellationToken ct)
    {
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return new FailedAttemptOutcome(0, null);
        return new FailedAttemptOutcome(reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetFieldValue<DateTimeOffset>(1));
    }

    private static async Task InsertAccountRowAsync(NpgsqlConnection conn, NpgsqlTransaction tx, StaffAccountRecord a, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO access.staff_account (account_id, username, display_name, password_hash, security_stamp, totp_secret_protected, last_totp_step, is_active, failed_login_count, lockout_end_utc)
            VALUES (@id, @u, @d, @p, @s, @t, @step, @a, @f, @l);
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

    private static void AddInsertParams(NpgsqlCommand cmd, StaffAccountRecord a)
    {
        cmd.Parameters.AddWithValue("id", a.AccountId);
        cmd.Parameters.AddWithValue("u", a.Username);
        cmd.Parameters.AddWithValue("d", a.DisplayName);
        cmd.Parameters.AddWithValue("p", a.PasswordHash);
        cmd.Parameters.AddWithValue("s", a.SecurityStamp);
        cmd.Parameters.AddWithValue("t", a.TotpSecretProtected);
        cmd.Parameters.AddWithValue("step", a.LastTotpStep);
        cmd.Parameters.AddWithValue("a", a.IsActive);
        cmd.Parameters.AddWithValue("f", a.FailedLoginCount);
        cmd.Parameters.AddWithValue("l", (object?)a.LockoutEndUtc ?? DBNull.Value);
    }

    private static StaffAccountRecord MapAccount(NpgsqlDataReader r, ClinicRole[] roles) =>
        new(
            r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
            r.GetString(5), r.GetInt64(6), r.GetBoolean(7), r.GetInt32(8),
            r.IsDBNull(9) ? null : r.GetFieldValue<DateTimeOffset>(9), roles);
}

using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresStaffAccountStore(NpgsqlDataSource dataSource) : IStaffAccountStore
{
    private const string SelectColumns =
        "account_id, username, display_name, password_hash, security_stamp, totp_secret_protected, last_totp_step, is_active, failed_login_count, lockout_end_utc";

    private const string ActiveDentistsSql = """
        SELECT a.account_id, a.display_name
        FROM access.staff_account a
        JOIN access.staff_role r ON r.account_id = a.account_id
        WHERE a.is_active = TRUE AND r.role_name = @role
        ORDER BY a.display_name, a.account_id;
        """;

    private const string RecordFailedSql = """
        UPDATE access.staff_account
        SET failed_login_count = failed_login_count + 1,
            lockout_end_utc = CASE WHEN failed_login_count + 1 >= @max THEN @lockout ELSE lockout_end_utc END
        WHERE account_id = @id
        RETURNING failed_login_count, lockout_end_utc;
        """;

    private const string BootstrapGuardSql = """
        INSERT INTO access.bootstrap_state (singleton_id, completed_utc, owner_account_id)
        VALUES (1, @now, @aid)
        ON CONFLICT (singleton_id) DO NOTHING;
        """;

    private const string ConsumeTotpStepSql = """
        UPDATE access.staff_account
        SET last_totp_step = @step
        WHERE account_id = @id
          AND is_active = TRUE
          AND security_stamp = @stamp
          AND (lockout_end_utc IS NULL OR lockout_end_utc <= @now)
          AND last_totp_step < @step;
        """;

    public async Task<bool> TryBootstrapInitialOwnerAndDeviceAsync(
        StaffAccountRecord owner,
        IReadOnlyCollection<RecoveryCodeRecord> recoveryCodes,
        RegisteredDeviceRecord initialDevice,
        ActivityAuditEntry bootstrapAuditEntry,
        DateTimeOffset completedUtc,
        CancellationToken cancellationToken)
    {
        await using var conn = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken);
        if (!await TryClaimBootstrapSingletonAsync(conn, tx, owner.AccountId, completedUtc, cancellationToken))
        {
            await tx.RollbackAsync(cancellationToken);
            return false;
        }
        await InsertBootstrapEntitiesAsync(conn, tx, owner, recoveryCodes, initialDevice, bootstrapAuditEntry, cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return true;
    }

    public Task<StaffAccountRecord?> FindByUsernameAsync(string username, CancellationToken cancellationToken) =>
        FindSingleAsync("WHERE username = @val", username, cancellationToken);

    public Task<StaffAccountRecord?> FindByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
        FindSingleAsync("WHERE account_id = @val", accountId, cancellationToken);

    public async Task<IReadOnlyList<BookableDentistDto>> ListActiveDentistsAsync(CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand(ActiveDentistsSql);
        cmd.Parameters.AddWithValue("role", nameof(ClinicRole.Dentist));
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var rows = new List<BookableDentistDto>();
        while (await reader.ReadAsync(cancellationToken)) rows.Add(new(reader.GetGuid(0), reader.GetString(1)));
        return rows;
    }

    public async Task CreateAsync(
        StaffAccountRecord account,
        IReadOnlyCollection<RecoveryCodeRecord> recoveryCodes,
        CancellationToken cancellationToken)
    {
        await using var conn = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken);
        await InsertAccountRowAsync(conn, tx, account, cancellationToken);
        await InsertRolesAsync(conn, tx, account.AccountId, account.Roles, cancellationToken);
        await InsertRecoveryCodesAsync(conn, tx, recoveryCodes, cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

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

    public async Task<bool> TryConsumeTotpStepAsync(
        Guid accountId, string expectedSecurityStamp, long matchedStep, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand(ConsumeTotpStepSql);
        cmd.Parameters.AddWithValue("id", accountId);
        cmd.Parameters.AddWithValue("stamp", expectedSecurityStamp);
        cmd.Parameters.AddWithValue("step", matchedStep);
        cmd.Parameters.AddWithValue("now", nowUtc);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public Task DeactivateAsync(Guid accountId, string newSecurityStamp, DateTimeOffset revokedUtc, CancellationToken cancellationToken) =>
        ExecuteAtomicAccountAndRevokeAsync(
            "UPDATE access.staff_account SET is_active = FALSE, security_stamp = @s WHERE account_id = @id;",
            accountId, newSecurityStamp, null, revokedUtc, cancellationToken);

    public Task UpdatePasswordAsync(Guid accountId, string newPasswordHash, string newSecurityStamp, DateTimeOffset revokedUtc, CancellationToken cancellationToken) =>
        ExecuteAtomicAccountAndRevokeAsync(
            "UPDATE access.staff_account SET password_hash = @v, security_stamp = @s, failed_login_count = 0, lockout_end_utc = NULL WHERE account_id = @id;",
            accountId, newSecurityStamp, newPasswordHash, revokedUtc, cancellationToken);

    public async Task ResetMfaAtomicAsync(
        Guid accountId,
        string newProtectedSecret,
        string newSecurityStamp,
        IReadOnlyCollection<RecoveryCodeRecord> newRecoveryCodes,
        DateTimeOffset revokedUtc,
        CancellationToken cancellationToken)
    {
        await using var conn = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken);
        await ExecuteInTxAsync(conn, tx, "UPDATE access.staff_account SET totp_secret_protected = @v, last_totp_step = -1, security_stamp = @s WHERE account_id = @id;", accountId, newSecurityStamp, newProtectedSecret, cancellationToken);
        await ExecuteInTxAsync(conn, tx, "DELETE FROM access.recovery_code WHERE account_id = @id;", accountId, null, null, cancellationToken);
        await InsertRecoveryCodesAsync(conn, tx, newRecoveryCodes, cancellationToken);
        await RevokeSessionsInTxAsync(conn, tx, accountId, revokedUtc, cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task ReplaceRolesAsync(Guid accountId, IReadOnlyCollection<ClinicRole> roles, string newSecurityStamp, DateTimeOffset revokedUtc, CancellationToken cancellationToken)
    {
        await using var conn = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken);
        await ExecuteInTxAsync(conn, tx, "DELETE FROM access.staff_role WHERE account_id = @id;", accountId, null, null, cancellationToken);
        await InsertRolesAsync(conn, tx, accountId, roles, cancellationToken);
        await ExecuteInTxAsync(conn, tx, "UPDATE access.staff_account SET security_stamp = @s WHERE account_id = @id;", accountId, newSecurityStamp, null, cancellationToken);
        await RevokeSessionsInTxAsync(conn, tx, accountId, revokedUtc, cancellationToken);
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

    private async Task ExecuteAtomicAccountAndRevokeAsync(string sql, Guid accountId, string stamp, string? val, DateTimeOffset revokedUtc, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await ExecuteInTxAsync(conn, tx, sql, accountId, stamp, val, ct);
        await RevokeSessionsInTxAsync(conn, tx, accountId, revokedUtc, ct);
        await tx.CommitAsync(ct);
    }

    private static async Task<bool> TryClaimBootstrapSingletonAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid ownerId, DateTimeOffset now, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(BootstrapGuardSql, conn, tx);
        cmd.Parameters.AddWithValue("now", now);
        cmd.Parameters.AddWithValue("aid", ownerId);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    private static async Task InsertBootstrapEntitiesAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, StaffAccountRecord owner,
        IReadOnlyCollection<RecoveryCodeRecord> codes, RegisteredDeviceRecord device, ActivityAuditEntry auditEntry, CancellationToken ct)
    {
        await InsertDeviceRowAsync(conn, tx, device, ct);
        await InsertAccountRowAsync(conn, tx, owner, ct);
        await InsertRolesAsync(conn, tx, owner.AccountId, owner.Roles, ct);
        await InsertRecoveryCodesAsync(conn, tx, codes, ct);
        await InsertAuditRowAsync(conn, tx, auditEntry, ct);
    }

    private const string InsertAuditSql =
        "INSERT INTO access.activity (activity_id, occurred_utc, actor_account_id, transmitting_account_id, action, resource_type, resource_id, outcome) VALUES (@id, @o, @a, @t, @act, @rt, @ri, @out);";

    private static async Task InsertAuditRowAsync(NpgsqlConnection conn, NpgsqlTransaction tx, ActivityAuditEntry e, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(InsertAuditSql, conn, tx);
        cmd.Parameters.AddWithValue("id", e.ActivityId);
        cmd.Parameters.AddWithValue("o", e.OccurredUtc);
        cmd.Parameters.AddWithValue("a", (object?)e.ActorAccountId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("t", (object?)e.TransmittingAccountId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("act", e.Action);
        cmd.Parameters.AddWithValue("rt", e.ResourceType);
        cmd.Parameters.AddWithValue("ri", e.ResourceId);
        cmd.Parameters.AddWithValue("out", e.Outcome);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertDeviceRowAsync(NpgsqlConnection conn, NpgsqlTransaction tx, RegisteredDeviceRecord d, CancellationToken ct)
    {
        const string sql = "INSERT INTO access.registered_device (device_id, label, credential_hash, credential_version, is_shared_workstation, is_blocked, last_contact_utc) VALUES (@id, @l, @ch, @v, @s, @b, @c);";
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("id", d.DeviceId);
        cmd.Parameters.AddWithValue("l", d.Label);
        cmd.Parameters.AddWithValue("ch", d.CredentialHash);
        cmd.Parameters.AddWithValue("v", d.CredentialVersion);
        cmd.Parameters.AddWithValue("s", d.IsSharedWorkstation);
        cmd.Parameters.AddWithValue("b", d.IsBlocked);
        cmd.Parameters.AddWithValue("c", d.LastContactUtc);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task ExecuteInTxAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string sql, Guid id, string? stamp, string? val, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("id", id);
        if (stamp is not null) cmd.Parameters.AddWithValue("s", stamp);
        if (val is not null) cmd.Parameters.AddWithValue("v", val);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task RevokeSessionsInTxAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid accountId, DateTimeOffset revokedUtc, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("UPDATE access.session SET revoked_utc = @r WHERE account_id = @id AND revoked_utc IS NULL;", conn, tx);
        cmd.Parameters.AddWithValue("id", accountId);
        cmd.Parameters.AddWithValue("r", revokedUtc);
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

    private static async Task InsertRecoveryCodesAsync(NpgsqlConnection conn, NpgsqlTransaction tx, IReadOnlyCollection<RecoveryCodeRecord> codes, CancellationToken ct)
    {
        foreach (var c in codes)
        {
            await using var cmd = new NpgsqlCommand("INSERT INTO access.recovery_code (code_id, account_id, code_hash, used_utc) VALUES (@id, @a, @h, NULL);", conn, tx);
            cmd.Parameters.AddWithValue("id", c.CodeId);
            cmd.Parameters.AddWithValue("a", c.AccountId);
            cmd.Parameters.AddWithValue("h", c.CodeHash);
            await cmd.ExecuteNonQueryAsync(ct);
        }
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

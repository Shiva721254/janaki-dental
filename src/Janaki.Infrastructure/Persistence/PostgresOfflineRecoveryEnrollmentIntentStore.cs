using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

// Only an immutable intent is created. No key, escrow envelope, or active enrollment exists here.
internal sealed class PostgresOfflineRecoveryEnrollmentIntentStore(PostgresClinicTransactionScope scope) : IOfflineRecoveryEnrollmentIntentStore
{
    private const string CreateSql = """
        WITH live AS MATERIALIZED (
            SELECT s.session_id, s.account_id, s.device_id, s.mfa_verified_utc, s.expires_utc, s.last_seen_utc,
                d.credential_version, sha256(convert_to(a.security_stamp, 'UTF8')) AS stamp_digest
            FROM access.session s
            JOIN access.staff_account a ON a.account_id = s.account_id
            JOIN access.registered_device d ON d.device_id = s.device_id
            WHERE s.session_id = @session AND s.account_id = @account AND s.device_id = @device
                AND s.mfa_verified_utc = @mfa AND s.revoked_utc IS NULL AND a.is_active
                AND s.account_security_stamp = a.security_stamp AND NOT d.is_blocked
                AND s.device_credential_version = d.credential_version
            FOR SHARE OF s, a, d
        ), timed AS MATERIALIZED (
            SELECT live.*, clock_timestamp() AS now_utc,
                ARRAY(SELECT r.role_name FROM access.staff_role r WHERE r.account_id = live.account_id
                    ORDER BY r.role_name COLLATE "C") AS current_roles
            FROM live
        )
        INSERT INTO access.offline_recovery_enrollment_intent
            (intent_id, recovery_version, account_id, device_id, partition_name, session_id, intended_roles,
             device_credential_version, account_stamp_digest, mfa_verified_utc, created_utc)
        SELECT @id, @version, account_id, device_id, @partition, session_id, current_roles,
            credential_version, stamp_digest, mfa_verified_utc, now_utc
        FROM timed
        WHERE current_roles = @roles AND mfa_verified_utc <= now_utc
            AND now_utc - mfa_verified_utc < INTERVAL '5 minutes'
            AND now_utc < expires_utc AND last_seen_utc <= now_utc AND now_utc - last_seen_utc < INTERVAL '10 minutes'
        ON CONFLICT DO NOTHING;
        """;

    private const string FindSql = """
        SELECT intent_id, recovery_version, account_id, device_id, partition_name, session_id, intended_roles,
            device_credential_version, mfa_verified_utc, created_utc
        FROM access.offline_recovery_enrollment_intent WHERE intent_id = @id;
        """;

    public async Task<bool> TryCreateAsync(OfflineRecoveryBinding binding, SessionValidationResult verifiedSession, CancellationToken ct)
    {
        scope.RequireActive();
        if (!Matches(binding, verifiedSession)) return false;
        await using var cmd = scope.CreateRequiredCommand(CreateSql);
        AddBindingParameters(cmd, binding);
        AddSessionParameters(cmd, verifiedSession);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<OfflineRecoveryEnrollmentIntent?> FindAsync(Guid intentId, CancellationToken ct)
    {
        await using var cmd = scope.CreateRequiredCommand(FindSql);
        cmd.Parameters.AddWithValue("id", intentId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Map(reader) : null;
    }

    private static bool Matches(OfflineRecoveryBinding binding, SessionValidationResult session) =>
        session.IsValid && session.FailureReason is null && session.SessionId is Guid id && id != Guid.Empty &&
        session.MfaVerifiedUtc.HasValue && binding.RecordId != Guid.Empty && binding.Version == 1 &&
        binding.AccountId != Guid.Empty && session.AccountId == binding.AccountId && !string.IsNullOrWhiteSpace(binding.DeviceId) &&
        string.Equals(session.DeviceId, binding.DeviceId, StringComparison.Ordinal) && binding.Partition == "reception_schedule" &&
        session.Roles.Count > 0 && session.Roles.All(Enum.IsDefined) && session.Permissions.Contains(ClinicPermissions.AppointmentsRead, StringComparer.Ordinal);

    private static void AddBindingParameters(NpgsqlCommand cmd, OfflineRecoveryBinding binding)
    {
        cmd.Parameters.AddWithValue("id", binding.RecordId);
        cmd.Parameters.AddWithValue("version", binding.Version);
        cmd.Parameters.AddWithValue("account", binding.AccountId);
        cmd.Parameters.AddWithValue("device", binding.DeviceId);
        cmd.Parameters.AddWithValue("partition", binding.Partition);
    }

    private static void AddSessionParameters(NpgsqlCommand cmd, SessionValidationResult session)
    {
        cmd.Parameters.AddWithValue("session", session.SessionId!.Value);
        cmd.Parameters.AddWithValue("mfa", session.MfaVerifiedUtc!.Value);
        cmd.Parameters.AddWithValue("roles", session.Roles.Select(role => role.ToString()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
    }

    private static OfflineRecoveryEnrollmentIntent Map(NpgsqlDataReader reader) =>
        new(new(reader.GetGuid(0), reader.GetInt64(1), reader.GetGuid(2), reader.GetString(3), reader.GetString(4)), reader.GetGuid(5),
            reader.GetFieldValue<string[]>(6).Select(Enum.Parse<ClinicRole>).ToArray(), reader.GetInt32(7),
            reader.GetFieldValue<DateTimeOffset>(8), reader.GetFieldValue<DateTimeOffset>(9));
}

internal sealed class UnavailableOfflineRecoveryEnrollmentIntentStore : IOfflineRecoveryEnrollmentIntentStore
{
    private const string Failure = "Recovery enrollment intent persistence requires PostgreSQL.";

    public Task<bool> TryCreateAsync(OfflineRecoveryBinding binding, SessionValidationResult verifiedSession, CancellationToken ct) =>
        Task.FromException<bool>(new InvalidOperationException(Failure));

    public Task<OfflineRecoveryEnrollmentIntent?> FindAsync(Guid intentId, CancellationToken ct) =>
        Task.FromException<OfflineRecoveryEnrollmentIntent?>(new InvalidOperationException(Failure));
}

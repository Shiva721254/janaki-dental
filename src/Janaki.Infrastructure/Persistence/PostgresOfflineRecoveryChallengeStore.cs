using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

// No key material is persisted. Consumption must commit with its eventual audit before any release.
internal sealed partial class PostgresOfflineRecoveryChallengeStore(PostgresClinicTransactionScope scope) : IOfflineRecoveryChallengeStore
{
    private const string CreateSql = """
        INSERT INTO access.offline_recovery_challenge
            (challenge_id, recovery_record_id, recovery_version, account_id, device_id, partition_name,
             session_id, mfa_verified_utc, recipient_thumbprint, issued_utc, expires_utc)
        SELECT @id, @record, @version, @account, @device, @partition, @session, @mfa, @thumbprint, @issued, @expires
        FROM access.session s
        WHERE s.session_id = @session AND s.account_id = @account AND s.device_id = @device AND s.mfa_verified_utc = @mfa
        ON CONFLICT (challenge_id) DO NOTHING;
        """;

    private const string FindSql = """
        SELECT c.challenge_id, c.recovery_record_id, c.recovery_version, c.account_id, c.device_id, c.partition_name,
            c.session_id, c.mfa_verified_utc, c.recipient_thumbprint, c.issued_utc, c.expires_utc, u.challenge_id IS NOT NULL
        FROM access.offline_recovery_challenge c
        LEFT JOIN access.offline_recovery_consumption u ON u.challenge_id = c.challenge_id
        WHERE c.challenge_id = @id;
        """;

    private const string LockSql = "SELECT pg_advisory_xact_lock(hashtextextended(CAST(@id AS text), 7741903));";

    private const string ConsumeSql = """
        WITH live AS MATERIALIZED (
            SELECT c.challenge_id, c.issued_utc, c.expires_utc, c.mfa_verified_utc,
                s.expires_utc AS session_expires_utc, s.last_seen_utc
            FROM access.offline_recovery_challenge c
            JOIN access.session s ON s.session_id = c.session_id AND s.account_id = c.account_id AND s.device_id = c.device_id
            JOIN access.staff_account a ON a.account_id = c.account_id
            JOIN access.registered_device d ON d.device_id = c.device_id
            WHERE c.challenge_id = @id AND c.recovery_record_id = @record AND c.recovery_version = @version
                AND c.account_id = @account AND c.device_id = @device AND c.partition_name = @partition
                AND c.session_id = @session AND c.mfa_verified_utc = @mfa AND c.recipient_thumbprint = @thumbprint
                AND c.issued_utc = @issued AND c.expires_utc = @expires
                AND s.revoked_utc IS NULL AND s.mfa_verified_utc = c.mfa_verified_utc
                AND a.is_active AND a.security_stamp = s.account_security_stamp
                AND NOT d.is_blocked AND d.credential_version = s.device_credential_version
            FOR SHARE OF s, a, d
        ), timed AS MATERIALIZED (
            SELECT live.*, clock_timestamp() AS now_utc FROM live
        )
        INSERT INTO access.offline_recovery_consumption (challenge_id, consumed_utc)
        SELECT challenge_id, now_utc FROM timed
        WHERE issued_utc <= now_utc AND now_utc < expires_utc
            AND mfa_verified_utc <= now_utc AND now_utc - mfa_verified_utc < INTERVAL '5 minutes'
            AND now_utc < session_expires_utc AND last_seen_utc <= now_utc
            AND now_utc - last_seen_utc < INTERVAL '10 minutes'
        ON CONFLICT (challenge_id) DO NOTHING;
        """;

    public async Task<bool> TryCreateAsync(OfflineRecoveryChallenge challenge, CancellationToken ct)
    {
        scope.RequireActive();
        if (challenge.IsConsumed) return false;
        await using var cmd = scope.CreateRequiredCommand(CreateSql);
        AddParameters(cmd, challenge);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<OfflineRecoveryChallenge?> FindAsync(Guid challengeId, CancellationToken ct)
    {
        await using var cmd = scope.CreateRequiredCommand(FindSql);
        cmd.Parameters.AddWithValue("id", challengeId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Map(reader) : null;
    }

    public async Task<bool> TryConsumeAsync(OfflineRecoveryChallenge expected, CancellationToken ct)
    {
        scope.RequireActive();
        if (expected.IsConsumed || expected.ChallengeId == Guid.Empty) return false;
        await AcquireLockAsync(expected.ChallengeId, ct);
        await using var cmd = scope.CreateRequiredCommand(ConsumeSql);
        AddParameters(cmd, expected);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    private async Task AcquireLockAsync(Guid challengeId, CancellationToken ct)
    {
        await using var cmd = scope.CreateRequiredCommand(LockSql);
        cmd.Parameters.AddWithValue("id", challengeId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static void AddParameters(NpgsqlCommand cmd, OfflineRecoveryChallenge challenge)
    {
        cmd.Parameters.AddWithValue("id", challenge.ChallengeId);
        AddBindingParameters(cmd, challenge.Binding);
        cmd.Parameters.AddWithValue("session", challenge.SessionId);
        cmd.Parameters.AddWithValue("mfa", challenge.MfaVerifiedUtc);
        cmd.Parameters.AddWithValue("thumbprint", challenge.RecipientThumbprint);
        cmd.Parameters.AddWithValue("issued", challenge.IssuedUtc);
        cmd.Parameters.AddWithValue("expires", challenge.ExpiresUtc);
    }

    private static void AddBindingParameters(NpgsqlCommand cmd, OfflineRecoveryBinding binding)
    {
        cmd.Parameters.AddWithValue("record", binding.RecordId);
        cmd.Parameters.AddWithValue("version", binding.Version);
        cmd.Parameters.AddWithValue("account", binding.AccountId);
        cmd.Parameters.AddWithValue("device", binding.DeviceId);
        cmd.Parameters.AddWithValue("partition", binding.Partition);
    }

    private static OfflineRecoveryChallenge Map(NpgsqlDataReader reader) =>
        new(reader.GetGuid(0), new(reader.GetGuid(1), reader.GetInt64(2), reader.GetGuid(3), reader.GetString(4), reader.GetString(5)),
            reader.GetGuid(6), reader.GetFieldValue<DateTimeOffset>(7), reader.GetString(8),
            reader.GetFieldValue<DateTimeOffset>(9), reader.GetFieldValue<DateTimeOffset>(10), reader.GetBoolean(11));
}

internal sealed class UnavailableOfflineRecoveryChallengeStore : IOfflineRecoveryChallengeStore
{
    private const string Failure = "Recovery challenge persistence requires PostgreSQL.";

    public Task<bool> TryCreateAsync(OfflineRecoveryChallenge challenge, CancellationToken ct) =>
        Task.FromException<bool>(new InvalidOperationException(Failure));

    public Task<OfflineRecoveryChallenge?> FindAsync(Guid challengeId, CancellationToken ct) =>
        Task.FromException<OfflineRecoveryChallenge?>(new InvalidOperationException(Failure));

    public Task<bool> TryConsumeAsync(OfflineRecoveryChallenge expected, CancellationToken ct) =>
        Task.FromException<bool>(new InvalidOperationException(Failure));

    public Task<bool> TryRecordStepUpAsync(OfflineRecoveryStepUpEvidence evidence, SessionValidationResult verifiedSession, CancellationToken ct) =>
        Task.FromException<bool>(new InvalidOperationException(Failure));

    public Task<OfflineRecoveryStepUpEvidence?> FindStepUpAsync(Guid challengeId, CancellationToken ct) =>
        Task.FromException<OfflineRecoveryStepUpEvidence?>(new InvalidOperationException(Failure));

    public Task<bool> TryReserveEvidenceAsync(OfflineRecoveryReservationAttempt attempt, SessionValidationResult verifiedSession, CancellationToken ct) =>
        Task.FromException<bool>(new InvalidOperationException(Failure));

    public Task<OfflineRecoveryCandidateReservation?> FindReservationAsync(Guid challengeId, CancellationToken ct) =>
        Task.FromException<OfflineRecoveryCandidateReservation?>(new InvalidOperationException(Failure));
}

using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

internal sealed partial class PostgresOfflineRecoveryChallengeStore
{
    private const string RecordStepUpSql = """
        WITH live AS MATERIALIZED (
            SELECT c.challenge_id, c.account_id, c.issued_utc, c.expires_utc, c.mfa_verified_utc,
                s.expires_utc AS session_expires_utc, s.last_seen_utc, d.credential_version,
                sha256(convert_to(a.security_stamp, 'UTF8')) AS stamp_digest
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
                AND NOT EXISTS (SELECT 1 FROM access.offline_recovery_consumption u WHERE u.challenge_id = c.challenge_id)
            FOR SHARE OF s, a, d
        ), timed AS MATERIALIZED (
            SELECT live.*, clock_timestamp() AS now_utc,
                ARRAY(SELECT r.role_name FROM access.staff_role r WHERE r.account_id = live.account_id
                    ORDER BY r.role_name COLLATE "C") AS current_roles
            FROM live
        )
        INSERT INTO access.offline_recovery_step_up
            (challenge_id, evidence_id, device_credential_version, account_stamp_digest, verified_utc, expires_utc, recorded_utc)
        SELECT challenge_id, @evidence, credential_version, stamp_digest, @verified, @proof_expires, now_utc
        FROM timed
        WHERE credential_version = @credential AND stamp_digest = @stamp AND current_roles = @roles
            AND issued_utc <= @verified AND @verified <= now_utc AND now_utc < @proof_expires
            AND @proof_expires <= expires_utc AND @proof_expires <= @verified + INTERVAL '1 minute'
            AND issued_utc <= now_utc AND now_utc < expires_utc
            AND mfa_verified_utc <= now_utc AND now_utc - mfa_verified_utc < INTERVAL '5 minutes'
            AND now_utc < session_expires_utc AND last_seen_utc <= now_utc
            AND now_utc - last_seen_utc < INTERVAL '10 minutes'
        ON CONFLICT DO NOTHING;
        """;

    private const string FindStepUpSql = """
        SELECT c.challenge_id, c.recovery_record_id, c.recovery_version, c.account_id, c.device_id, c.partition_name,
            c.session_id, c.mfa_verified_utc, c.recipient_thumbprint, c.issued_utc, c.expires_utc, u.challenge_id IS NOT NULL,
            e.evidence_id, e.device_credential_version, e.account_stamp_digest, e.verified_utc, e.expires_utc
        FROM access.offline_recovery_step_up e
        JOIN access.offline_recovery_challenge c ON c.challenge_id = e.challenge_id
        LEFT JOIN access.offline_recovery_consumption u ON u.challenge_id = c.challenge_id
        WHERE e.challenge_id = @id;
        """;

    public async Task<bool> TryRecordStepUpAsync(OfflineRecoveryStepUpEvidence evidence, SessionValidationResult verifiedSession, CancellationToken ct)
    {
        scope.RequireActive();
        if (!MatchesStepUpPrincipal(evidence, verifiedSession)) return false;
        await AcquireLockAsync(evidence.Challenge.ChallengeId, ct);
        await using var cmd = scope.CreateRequiredCommand(RecordStepUpSql);
        AddParameters(cmd, evidence.Challenge);
        AddStepUpParameters(cmd, evidence, verifiedSession);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<OfflineRecoveryStepUpEvidence?> FindStepUpAsync(Guid challengeId, CancellationToken ct)
    {
        await using var cmd = scope.CreateRequiredCommand(FindStepUpSql);
        cmd.Parameters.AddWithValue("id", challengeId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? MapStepUp(reader) : null;
    }

    private static bool MatchesStepUpPrincipal(OfflineRecoveryStepUpEvidence evidence, SessionValidationResult session) =>
        evidence.EvidenceId != Guid.Empty && !evidence.Challenge.IsConsumed && evidence.LiveBinding.SessionId == evidence.Challenge.SessionId &&
        evidence.LiveBinding.DeviceCredentialVersion > 0 && evidence.LiveBinding.AccountStampDigest is { Length: 64 } digest && digest.All(char.IsAsciiHexDigitUpper) &&
        session.IsValid && session.FailureReason is null && session.SessionId == evidence.Challenge.SessionId &&
        session.AccountId == evidence.Challenge.Binding.AccountId && session.DeviceId == evidence.Challenge.Binding.DeviceId &&
        session.MfaVerifiedUtc == evidence.Challenge.MfaVerifiedUtc && session.Roles.Count > 0 && session.Roles.All(Enum.IsDefined) &&
        session.Permissions.Contains(ClinicPermissions.AppointmentsRead, StringComparer.Ordinal);

    private static void AddStepUpParameters(NpgsqlCommand cmd, OfflineRecoveryStepUpEvidence evidence, SessionValidationResult session)
    {
        cmd.Parameters.AddWithValue("evidence", evidence.EvidenceId);
        cmd.Parameters.AddWithValue("credential", evidence.LiveBinding.DeviceCredentialVersion);
        cmd.Parameters.AddWithValue("stamp", Convert.FromHexString(evidence.LiveBinding.AccountStampDigest));
        cmd.Parameters.AddWithValue("verified", evidence.VerifiedUtc);
        cmd.Parameters.AddWithValue("proof_expires", evidence.ExpiresUtc);
        cmd.Parameters.AddWithValue("roles", session.Roles.Select(role => role.ToString()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
    }

    private static OfflineRecoveryStepUpEvidence MapStepUp(NpgsqlDataReader reader) =>
        new(reader.GetGuid(12), Map(reader), new(reader.GetGuid(6), reader.GetInt32(13), Convert.ToHexString(reader.GetFieldValue<byte[]>(14))),
            reader.GetFieldValue<DateTimeOffset>(15), reader.GetFieldValue<DateTimeOffset>(16));
}

using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

internal sealed partial class PostgresOfflineRecoveryChallengeStore
{
    // One statement consumes the challenge and reserves the actual durable proof. The outer service adds its audit.
    private const string ReserveEvidenceSql = """
        WITH live AS MATERIALIZED (
            SELECT c.challenge_id, e.evidence_id, c.issued_utc, c.expires_utc, c.mfa_verified_utc,
                e.verified_utc, e.expires_utc AS evidence_expires_utc, e.recorded_utc,
                s.expires_utc AS session_expires_utc, s.last_seen_utc, i.intended_roles, c.account_id
            FROM access.offline_recovery_challenge c
            JOIN access.offline_recovery_step_up e ON e.challenge_id = c.challenge_id
            JOIN access.offline_recovery_enrollment_intent i ON i.intent_id = c.recovery_record_id AND i.recovery_version = c.recovery_version
                AND i.account_id = c.account_id AND i.device_id = c.device_id AND i.partition_name = c.partition_name
            JOIN access.session s ON s.session_id = c.session_id AND s.account_id = c.account_id AND s.device_id = c.device_id
            JOIN access.staff_account a ON a.account_id = c.account_id
            JOIN access.registered_device d ON d.device_id = c.device_id
            WHERE c.challenge_id = @id AND e.evidence_id = @evidence AND c.recipient_thumbprint = @thumbprint
                AND c.session_id = @session AND c.account_id = @account AND c.device_id = @device AND c.mfa_verified_utc = @mfa
                AND c.partition_name = 'reception_schedule' AND s.revoked_utc IS NULL AND s.mfa_verified_utc = c.mfa_verified_utc
                AND a.is_active AND a.security_stamp = s.account_security_stamp AND NOT d.is_blocked
                AND d.credential_version = s.device_credential_version AND d.credential_version = e.device_credential_version
                AND d.credential_version = i.device_credential_version
                AND e.account_stamp_digest = sha256(convert_to(a.security_stamp, 'UTF8'))
                AND i.account_stamp_digest = e.account_stamp_digest
                AND i.created_utc <= c.issued_utc
            FOR SHARE OF s, a, d
        ), timed AS MATERIALIZED (
            SELECT live.*, clock_timestamp() AS now_utc,
                ARRAY(SELECT r.role_name FROM access.staff_role r WHERE r.account_id = live.account_id
                    ORDER BY r.role_name COLLATE "C") AS current_roles
            FROM live
        ), consumed AS (
            INSERT INTO access.offline_recovery_consumption (challenge_id, consumed_utc)
            SELECT challenge_id, now_utc FROM timed
            WHERE current_roles = @roles AND current_roles = intended_roles
                AND issued_utc <= verified_utc AND verified_utc <= recorded_utc AND recorded_utc <= now_utc
                AND now_utc < evidence_expires_utc AND evidence_expires_utc <= expires_utc
                AND evidence_expires_utc <= verified_utc + INTERVAL '1 minute'
                AND issued_utc <= now_utc AND now_utc < expires_utc
                AND mfa_verified_utc <= now_utc AND now_utc - mfa_verified_utc < INTERVAL '5 minutes'
                AND now_utc < session_expires_utc AND last_seen_utc <= now_utc
                AND now_utc - last_seen_utc < INTERVAL '10 minutes'
            ON CONFLICT (challenge_id) DO NOTHING RETURNING challenge_id, consumed_utc
        )
        INSERT INTO access.offline_recovery_candidate_reservation (challenge_id, reservation_id, evidence_id, reserved_utc)
        SELECT challenge_id, @reservation, @evidence, consumed_utc FROM consumed;
        """;

    public async Task<bool> TryReserveEvidenceAsync(OfflineRecoveryReservationAttempt attempt, SessionValidationResult verifiedSession, CancellationToken ct)
    {
        scope.RequireActive();
        if (!IsValidReservationAttempt(attempt, verifiedSession)) return false;
        await AcquireLockAsync(attempt.ChallengeId, ct);
        await using var cmd = scope.CreateRequiredCommand(ReserveEvidenceSql);
        cmd.Parameters.AddWithValue("id", attempt.ChallengeId);
        cmd.Parameters.AddWithValue("evidence", attempt.EvidenceId);
        cmd.Parameters.AddWithValue("reservation", attempt.ReservationId);
        cmd.Parameters.AddWithValue("thumbprint", attempt.VerifiedRecipientThumbprint);
        AddReservationSession(cmd, verifiedSession);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    private static bool IsValidReservationAttempt(OfflineRecoveryReservationAttempt attempt, SessionValidationResult session) =>
        attempt.ReservationId != Guid.Empty && attempt.ChallengeId != Guid.Empty && attempt.EvidenceId != Guid.Empty &&
        attempt.VerifiedRecipientThumbprint is { Length: 64 } thumbprint && thumbprint.All(char.IsAsciiHexDigitUpper) &&
        session.IsValid && session.FailureReason is null && session.SessionId is Guid id && id != Guid.Empty &&
        session.AccountId is Guid account && account != Guid.Empty && !string.IsNullOrWhiteSpace(session.DeviceId) &&
        session.MfaVerifiedUtc.HasValue && session.Roles.Count > 0 && session.Roles.All(Enum.IsDefined) &&
        session.Permissions.Contains(ClinicPermissions.AppointmentsRead, StringComparer.Ordinal);

    private static void AddReservationSession(NpgsqlCommand cmd, SessionValidationResult session)
    {
        cmd.Parameters.AddWithValue("session", session.SessionId!.Value);
        cmd.Parameters.AddWithValue("account", session.AccountId!.Value);
        cmd.Parameters.AddWithValue("device", session.DeviceId!);
        cmd.Parameters.AddWithValue("mfa", session.MfaVerifiedUtc!.Value);
        cmd.Parameters.AddWithValue("roles", session.Roles.Select(role => role.ToString()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
    }

    public async Task<OfflineRecoveryCandidateReservation?> FindReservationAsync(Guid challengeId, CancellationToken ct)
    {
        const string sql = "SELECT reservation_id, challenge_id, evidence_id, reserved_utc FROM access.offline_recovery_candidate_reservation WHERE challenge_id = @id;";
        await using var cmd = scope.CreateRequiredCommand(sql);
        cmd.Parameters.AddWithValue("id", challengeId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetFieldValue<DateTimeOffset>(3)) : null;
    }
}

using Janaki.Contracts;

namespace Janaki.Modules.Access;

// Internal candidate proof-reservation only. No active enrollment, provider call, public endpoint or release grant.
internal sealed class OfflineRecoveryCandidateReservationService(IAccessAuthenticationPort authentication,
    IOfflineRecoveryChallengeStore challenges, IOfflineRecoveryEligibilityPolicy eligibility, IClinicTransactionScope transaction,
    IActivityAuditPort audit, IClinicClock clock, IOfflineRecoveryRecipientKeyParser recipientKeys) : IOfflineRecoveryCandidateReservationService
{
    public Task<Guid?> ReserveAsync(string sessionToken, Guid challengeId, string recipientSpkiBase64, CancellationToken ct) =>
        transaction.ExecuteAsync(token => ReserveAndAuditAsync(sessionToken, challengeId, recipientSpkiBase64, token), ct);

    private async Task<Guid?> ReserveAndAuditAsync(string token, Guid challengeId, string recipientSpkiBase64, CancellationToken ct)
    {
        var session = await authentication.ValidateSessionAsync(token, ct);
        var reservationId = await ReserveVerifiedEvidenceAsync(session, challengeId, recipientSpkiBase64, ct);
        await audit.RecordAsync(session.IsValid ? session.AccountId : null, "offline_recovery.candidate_reservation", "recovery_candidate",
            (reservationId ?? challengeId).ToString("D"), reservationId.HasValue ? "reserved_candidate" : "denied", ct);
        return reservationId;
    }

    private async Task<Guid?> ReserveVerifiedEvidenceAsync(SessionValidationResult session, Guid challengeId, string recipientSpkiBase64, CancellationToken ct)
    {
        if (!session.IsValid || challengeId == Guid.Empty) return null;
        var thumbprint = recipientKeys.Thumbprint(recipientSpkiBase64);
        if (thumbprint is null) return null;
        var evidence = await challenges.FindStepUpAsync(challengeId, ct);
        if (evidence is null || evidence.Challenge.ChallengeId != challengeId || !eligibility.CanRequestStepUp(session, evidence.Challenge, clock.UtcNow)) return null;
        if (!string.Equals(thumbprint, evidence.Challenge.RecipientThumbprint, StringComparison.Ordinal)) return null;
        var attempt = new OfflineRecoveryReservationAttempt(Guid.NewGuid(), challengeId, evidence.EvidenceId, thumbprint);
        return await challenges.TryReserveEvidenceAsync(attempt, session, ct) ? attempt.ReservationId : null;
    }
}

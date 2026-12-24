using Janaki.Contracts;

namespace Janaki.Modules.Access;

// No endpoint or release grant. Verified evidence and audit commit together; reservation must separately consume durable proof.
internal sealed class OfflineRecoveryStepUpVerifier(IAccessAuthenticationPort authentication, ISessionStore sessions,
    IOfflineRecoveryChallengeStore challenges, IOfflineRecoveryEligibilityPolicy eligibility,
    IClinicTransactionScope transaction, IActivityAuditPort audit, IClinicClock clock) : IOfflineRecoveryStepUpVerifier
{
    public Task<OfflineRecoveryStepUpEvidence?> VerifyAsync(string sessionToken, Guid challengeId, string totpCode, CancellationToken ct) =>
        transaction.ExecuteAsync(token => VerifyAndAuditAsync(sessionToken, challengeId, totpCode, token), ct);

    private async Task<OfflineRecoveryStepUpEvidence?> VerifyAndAuditAsync(string token, Guid challengeId, string code, CancellationToken ct)
    {
        var before = await ReadStateAsync(token, challengeId, ct);
        var evidence = before is not null && IsTotpCode(code) ? await VerifyBoundAsync(token, before, code, ct) : null;
        await audit.RecordAsync(before?.Principal.AccountId, "offline_recovery.step_up", "recovery_challenge",
            challengeId.ToString("D"), evidence is null ? "denied" : "verified", ct);
        return evidence;
    }

    private async Task<OfflineRecoveryStepUpEvidence?> VerifyBoundAsync(string token, VerifiedState before, string code, CancellationToken ct)
    {
        if (!await authentication.VerifyStepUpMfaAsync(before.Challenge.Binding.AccountId, code, ct)) return null;
        var verifiedUtc = clock.UtcNow;
        var after = await ReadStateAsync(token, before.Challenge.ChallengeId, ct);
        if (after is null || !SameState(before, after)) return null;
        var expires = Min(verifiedUtc.AddMinutes(1), after.Challenge.ExpiresUtc);
        if (verifiedUtc < after.Challenge.IssuedUtc || clock.UtcNow < verifiedUtc || clock.UtcNow >= expires) return null;
        var evidence = new OfflineRecoveryStepUpEvidence(Guid.NewGuid(), after.Challenge, after.Binding, verifiedUtc, expires);
        return await challenges.TryRecordStepUpAsync(evidence, after.Principal, ct) ? evidence : null;
    }

    private async Task<VerifiedState?> ReadStateAsync(string token, Guid challengeId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || challengeId == Guid.Empty) return null;
        var challenge = await challenges.FindAsync(challengeId, ct);
        if (challenge is null || challenge.ChallengeId != challengeId) return null;
        if (await challenges.FindStepUpAsync(challengeId, ct) is not null) return null;
        var principal = await authentication.ValidateSessionAsync(token, ct);
        if (!eligibility.CanRequestStepUp(principal, challenge, clock.UtcNow)) return null;
        var session = await sessions.FindByTokenHashAsync(OpaqueTokenGenerator.HashSecret(token), ct);
        return session is not null && MatchesSession(principal, session) ? BuildState(principal, session, challenge) : null;
    }

    private bool MatchesSession(SessionValidationResult principal, SessionRecord session) =>
        IsCurrentSession(session, clock.UtcNow) && session.RevokedUtc is null && session.SessionId == principal.SessionId && session.AccountId == principal.AccountId &&
        string.Equals(session.DeviceId, principal.DeviceId, StringComparison.Ordinal) && session.MfaVerifiedUtc == principal.MfaVerifiedUtc &&
        session.DeviceCredentialVersion > 0 && !string.IsNullOrWhiteSpace(session.AccountSecurityStamp);

    private static bool IsCurrentSession(SessionRecord session, DateTimeOffset now) =>
        session.IssuedUtc <= session.LastSeenUtc && session.LastSeenUtc <= now && now < session.ExpiresUtc &&
        now - session.LastSeenUtc < TimeSpan.FromMinutes(10);

    private static VerifiedState BuildState(SessionValidationResult principal, SessionRecord session, OfflineRecoveryChallenge challenge) =>
        new(principal, challenge, new(session.SessionId, session.DeviceCredentialVersion, OpaqueTokenGenerator.HashSecret(session.AccountSecurityStamp)));

    private static bool SameState(VerifiedState before, VerifiedState after) =>
        before.Challenge == after.Challenge && before.Binding == after.Binding &&
        before.Principal.Roles.ToHashSet().SetEquals(after.Principal.Roles) &&
        before.Principal.Permissions.ToHashSet(StringComparer.Ordinal).SetEquals(after.Principal.Permissions);

    private static bool IsTotpCode(string code) => code is { Length: 6 } && code.All(char.IsAsciiDigit);

    private static DateTimeOffset Min(DateTimeOffset first, DateTimeOffset second) => first < second ? first : second;

    private sealed record VerifiedState(SessionValidationResult Principal, OfflineRecoveryChallenge Challenge, OfflineRecoverySessionBinding Binding);
}

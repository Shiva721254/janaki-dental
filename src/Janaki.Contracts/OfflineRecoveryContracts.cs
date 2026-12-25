namespace Janaki.Contracts;

// Internal server-side policy inputs, not HTTP request DTOs or authorization to release a key.
public sealed record OfflineRecoveryBinding(Guid RecordId, long Version, Guid AccountId, string DeviceId, string Partition);

public sealed record OfflineRecoveryEnrollment(OfflineRecoveryBinding Binding, IReadOnlyCollection<ClinicRole> EnrolledRoles, bool IsActive);

public sealed record OfflineRecoveryChallenge(Guid ChallengeId, OfflineRecoveryBinding Binding, Guid SessionId,
    DateTimeOffset MfaVerifiedUtc, string RecipientThumbprint, DateTimeOffset IssuedUtc, DateTimeOffset ExpiresUtc, bool IsConsumed);

public interface IOfflineRecoveryEligibilityPolicy
{
    bool CanBeginEnrollment(SessionValidationResult session, OfflineRecoveryBinding binding, DateTimeOffset nowUtc);

    bool CanEnroll(SessionValidationResult session, OfflineRecoveryEnrollment enrollment, DateTimeOffset nowUtc);

    bool CanRequestStepUp(SessionValidationResult session, OfflineRecoveryChallenge challenge, DateTimeOffset nowUtc);

    bool CanConsiderRelease(SessionValidationResult session, OfflineRecoveryEnrollment enrollment,
        OfflineRecoveryChallenge challenge, OfflineRecoveryStepUpEvidence? stepUp, OfflineRecoverySessionBinding? liveBinding,
        string? verifiedRecipientThumbprint, DateTimeOffset nowUtc);
}

// Candidate persistence port. All calls require an active clinic transaction.
// Consumption is only a reservation of a one-time challenge, never permission to release a key.
public interface IOfflineRecoveryChallengeStore
{
    Task<bool> TryCreateAsync(OfflineRecoveryChallenge challenge, CancellationToken ct);

    Task<OfflineRecoveryChallenge?> FindAsync(Guid challengeId, CancellationToken ct);

    Task<bool> TryConsumeAsync(OfflineRecoveryChallenge expected, CancellationToken ct);
    Task<bool> TryRecordStepUpAsync(OfflineRecoveryStepUpEvidence evidence, SessionValidationResult verifiedSession, CancellationToken ct);
    Task<OfflineRecoveryStepUpEvidence?> FindStepUpAsync(Guid challengeId, CancellationToken ct);
    Task<bool> TryReserveEvidenceAsync(OfflineRecoveryReservationAttempt attempt, SessionValidationResult verifiedSession, CancellationToken ct);
    Task<OfflineRecoveryCandidateReservation?> FindReservationAsync(Guid challengeId, CancellationToken ct);
}

// A pending enrollment intent cannot be interpreted as an enrolled or recoverable data key.
public sealed record OfflineRecoveryEnrollmentIntent(OfflineRecoveryBinding Binding, Guid SessionId,
    IReadOnlyCollection<ClinicRole> IntendedRoles, int DeviceCredentialVersion, DateTimeOffset MfaVerifiedUtc, DateTimeOffset CreatedUtc);

public sealed record OfflineRecoveryIntentResult(bool Created, Guid? IntentId);

public interface IOfflineRecoveryEnrollmentIntentStore
{
    Task<bool> TryCreateAsync(OfflineRecoveryBinding binding, SessionValidationResult verifiedSession, CancellationToken ct);

    Task<OfflineRecoveryEnrollmentIntent?> FindAsync(Guid intentId, CancellationToken ct);
}

// Server-only candidate orchestration; no controller or key-provider integration.
public interface IOfflineRecoveryEnrollmentIntentService
{
    Task<OfflineRecoveryIntentResult> CreateAsync(string sessionToken, string partition, CancellationToken ct);
}

// Server-only evidence. Only a committed ledger record is durable; neither this DTO nor its ID authorizes key release.
public sealed record OfflineRecoverySessionBinding(Guid SessionId, int DeviceCredentialVersion, string AccountStampDigest)
{
    public override string ToString() => "OfflineRecoverySessionBinding { [REDACTED] }";
}

public sealed record OfflineRecoveryStepUpEvidence(Guid EvidenceId, OfflineRecoveryChallenge Challenge,
    OfflineRecoverySessionBinding LiveBinding, DateTimeOffset VerifiedUtc, DateTimeOffset ExpiresUtc)
{
    public override string ToString() => "OfflineRecoveryStepUpEvidence { [REDACTED] }";
}

public interface IOfflineRecoveryStepUpVerifier
{
    Task<OfflineRecoveryStepUpEvidence?> VerifyAsync(string sessionToken, Guid challengeId, string totpCode, CancellationToken ct);
}

// Candidate evidence reservation only; an enrollment intent is not an active escrow enrollment.
public sealed record OfflineRecoveryReservationAttempt(Guid ReservationId, Guid ChallengeId, Guid EvidenceId, string VerifiedRecipientThumbprint);
public sealed record OfflineRecoveryCandidateReservation(Guid ReservationId, Guid ChallengeId, Guid EvidenceId, DateTimeOffset ReservedUtc);

public interface IOfflineRecoveryRecipientKeyParser
{
    string? Thumbprint(string? base64);
}

public interface IOfflineRecoveryCandidateReservationService
{
    Task<Guid?> ReserveAsync(string sessionToken, Guid challengeId, string recipientSpkiBase64, CancellationToken ct);
}

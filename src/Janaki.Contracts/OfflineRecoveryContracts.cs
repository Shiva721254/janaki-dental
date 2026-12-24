namespace Janaki.Contracts;

// Internal server-side policy inputs, not HTTP request DTOs or authorization to release a key.
public sealed record OfflineRecoveryBinding(Guid RecordId, long Version, Guid AccountId, string DeviceId, string Partition);

public sealed record OfflineRecoveryEnrollment(OfflineRecoveryBinding Binding, IReadOnlyCollection<ClinicRole> EnrolledRoles, bool IsActive);

public sealed record OfflineRecoveryChallenge(Guid ChallengeId, OfflineRecoveryBinding Binding, Guid SessionId,
    DateTimeOffset MfaVerifiedUtc, string RecipientThumbprint, DateTimeOffset IssuedUtc, DateTimeOffset ExpiresUtc, bool IsConsumed);

public interface IOfflineRecoveryEligibilityPolicy
{
    bool CanEnroll(SessionValidationResult session, OfflineRecoveryEnrollment enrollment, DateTimeOffset nowUtc);

    bool CanConsiderRelease(SessionValidationResult session, OfflineRecoveryEnrollment enrollment,
        OfflineRecoveryChallenge challenge, string? verifiedRecipientThumbprint, DateTimeOffset nowUtc);
}

// Candidate persistence port. All calls require an active clinic transaction.
// Consumption is only a reservation of a one-time challenge, never permission to release a key.
public interface IOfflineRecoveryChallengeStore
{
    Task<bool> TryCreateAsync(OfflineRecoveryChallenge challenge, CancellationToken ct);

    Task<OfflineRecoveryChallenge?> FindAsync(Guid challengeId, CancellationToken ct);

    Task<bool> TryConsumeAsync(OfflineRecoveryChallenge expected, CancellationToken ct);
}

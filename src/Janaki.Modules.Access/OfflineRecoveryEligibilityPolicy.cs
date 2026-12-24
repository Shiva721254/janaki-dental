using Janaki.Contracts;

namespace Janaki.Modules.Access;

// Candidate policy only: callers must obtain fresh live session and persisted records on the server.
// A true result never substitutes for an atomic challenge consume, audit, or provider authorization.
internal sealed class OfflineRecoveryEligibilityPolicy : IOfflineRecoveryEligibilityPolicy
{
    private static readonly TimeSpan MfaWindow = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ChallengeWindow = TimeSpan.FromMinutes(2);

    public bool CanBeginEnrollment(SessionValidationResult session, OfflineRecoveryBinding binding, DateTimeOffset nowUtc) =>
        IsFreshSession(session, nowUtc) && MatchesPrincipal(session, binding) && HasEligibleRoles(session);

    public bool CanEnroll(SessionValidationResult session, OfflineRecoveryEnrollment enrollment, DateTimeOffset nowUtc) =>
        enrollment.IsActive && CanBeginEnrollment(session, enrollment.Binding, nowUtc) &&
        session.Roles.ToHashSet().SetEquals(enrollment.EnrolledRoles);

    public bool CanConsiderRelease(SessionValidationResult session, OfflineRecoveryEnrollment enrollment,
        OfflineRecoveryChallenge challenge, string? verifiedRecipientThumbprint, DateTimeOffset nowUtc) =>
        CanEnroll(session, enrollment, nowUtc) && MatchesChallenge(session, enrollment, challenge) &&
        IsCurrentChallenge(challenge, nowUtc) && MatchesRecipient(challenge, verifiedRecipientThumbprint);

    private static bool IsFreshSession(SessionValidationResult session, DateTimeOffset nowUtc) =>
        session.IsValid && session.FailureReason is null && session.SessionId is Guid sessionId && sessionId != Guid.Empty &&
        session.MfaVerifiedUtc is DateTimeOffset auth && auth <= nowUtc && nowUtc - auth < MfaWindow;

    private static bool MatchesPrincipal(SessionValidationResult session, OfflineRecoveryBinding binding) =>
        binding.RecordId != Guid.Empty && binding.Version > 0 && binding.AccountId != Guid.Empty &&
        session.AccountId == binding.AccountId && !string.IsNullOrWhiteSpace(binding.DeviceId) &&
        string.Equals(session.DeviceId, binding.DeviceId, StringComparison.Ordinal) &&
        string.Equals(binding.Partition, "reception_schedule", StringComparison.Ordinal);

    private static bool HasEligibleRoles(SessionValidationResult session) =>
        session.Roles.Count > 0 && session.Roles.All(Enum.IsDefined) &&
        session.Permissions.Contains(ClinicPermissions.AppointmentsRead, StringComparer.Ordinal);

    private static bool MatchesChallenge(SessionValidationResult session, OfflineRecoveryEnrollment enrollment,
        OfflineRecoveryChallenge challenge) =>
        challenge.ChallengeId != Guid.Empty && !challenge.IsConsumed && challenge.Binding == enrollment.Binding &&
        challenge.SessionId == session.SessionId && challenge.MfaVerifiedUtc == session.MfaVerifiedUtc;

    private static bool IsCurrentChallenge(OfflineRecoveryChallenge challenge, DateTimeOffset nowUtc) =>
        challenge.IssuedUtc >= challenge.MfaVerifiedUtc && challenge.IssuedUtc <= nowUtc &&
        nowUtc < challenge.ExpiresUtc && challenge.ExpiresUtc - challenge.IssuedUtc <= ChallengeWindow;

    private static bool MatchesRecipient(OfflineRecoveryChallenge challenge, string? verifiedRecipientThumbprint) =>
        IsCanonicalThumbprint(verifiedRecipientThumbprint) &&
        string.Equals(challenge.RecipientThumbprint, verifiedRecipientThumbprint, StringComparison.Ordinal);

    private static bool IsCanonicalThumbprint(string? value) =>
        value is { Length: 64 } && value.All(c => char.IsAsciiHexDigitUpper(c));
}

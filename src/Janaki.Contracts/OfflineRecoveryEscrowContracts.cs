namespace Janaki.Contracts;

// Provider boundary only, not a wire DTO. No provider is approved or enabled.
public sealed record OfflineRecoveryWrappingKeyDescriptor(string KeyId, string Algorithm, string PublicKeySpkiBase64,
    DateTimeOffset NotBeforeUtc, DateTimeOffset ExpiresUtc);

public sealed record OfflineRecoveryEscrowEnvelope(OfflineRecoveryBinding Binding, string WrappingKeyId, string Algorithm, string WrappedDekBase64)
{
    public override string ToString() => "OfflineRecoveryEscrowEnvelope { [REDACTED] }";
}

public sealed record OfflineRecoveryRecipientKey(string Thumbprint, string PublicKeySpkiBase64);

public sealed record OfflineRecoveryRewrapRequest(Guid CommittedReservationAuditId, OfflineRecoveryChallenge Challenge,
    OfflineRecoveryEscrowEnvelope Escrow, OfflineRecoveryRecipientKey Recipient)
{
    public override string ToString() => "OfflineRecoveryRewrapRequest { [REDACTED] }";
}

public sealed record OfflineRecoveryRecipientEnvelope(string WrappingKeyId, string Algorithm, string RecipientWrappedDekBase64)
{
    public override string ToString() => "OfflineRecoveryRecipientEnvelope { [REDACTED] }";
}

// A provider implementation must independently enforce authenticated reservation and context binding.
// Identifiers in a request do not prove a committed reservation; do not trust caller-supplied records.
public interface IOfflineRecoveryEscrowProvider
{
    Task<OfflineRecoveryWrappingKeyDescriptor> GetEnrollmentWrappingKeyAsync(CancellationToken ct);

    Task<OfflineRecoveryRecipientEnvelope> RewrapAsync(OfflineRecoveryRewrapRequest request, CancellationToken ct);
}

public sealed class OfflineRecoveryProviderUnavailableException() : InvalidOperationException("No offline recovery escrow provider is configured.");

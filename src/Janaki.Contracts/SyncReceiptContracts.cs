using System.Text.Json.Serialization;

namespace Janaki.Contracts;

public static class SyncReceiptOutcome
{
    public const string Accepted = "accepted";
    public const string Conflict = "conflict";
}

public sealed record SyncReceiptContent(
    Guid SyncReceiptId,
    Guid OperationId,
    Guid ActorAccountId,
    string DeviceId,
    string Outcome,
    long? ServerRowVersion,
    DateTimeOffset OccurredUtc);

public sealed record SyncReceiptPublicJwk(
    [property: JsonPropertyName("kty")] string KeyType,
    [property: JsonPropertyName("crv")] string Curve,
    [property: JsonPropertyName("x")] string X,
    [property: JsonPropertyName("y")] string Y);

public sealed record SyncReceiptVerificationKey(
    [property: JsonPropertyName("key_id")] string KeyId,
    [property: JsonPropertyName("public_jwk")] SyncReceiptPublicJwk PublicJwk,
    [property: JsonPropertyName("not_before_utc")] DateTimeOffset NotBeforeUtc,
    [property: JsonPropertyName("expires_utc")] DateTimeOffset ExpiresUtc);

public sealed record SignedSyncReceipt(
    [property: JsonPropertyName("payload")] string Payload,
    [property: JsonPropertyName("signature")] string Signature)
{
    public override string ToString() => "SignedSyncReceipt { [REDACTED] }";
}

public interface ISyncReceiptSigner
{
    Task<SignedSyncReceipt> SignAsync(SyncReceiptContent content, CancellationToken cancellationToken);
    Task<IReadOnlyList<SyncReceiptVerificationKey>> GetVerificationKeysAsync(CancellationToken cancellationToken);
}

// Key handles never expose private material; production providers may delegate to KMS/HSM.
public interface ISyncReceiptSigningKey
{
    SyncReceiptVerificationKey VerificationKey { get; }
    Task<byte[]> SignEs256Async(ReadOnlyMemory<byte> canonicalPayload, CancellationToken cancellationToken);
}

public interface ISyncReceiptKeyProvider
{
    Task<ISyncReceiptSigningKey> GetActiveAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<SyncReceiptVerificationKey>> GetVerificationKeysAsync(CancellationToken cancellationToken);
}

public sealed class SyncReceiptProviderUnavailableException() : InvalidOperationException("No synchronization receipt signing provider is configured.");

using System.Security.Cryptography;
using Janaki.Contracts;

namespace Janaki.Infrastructure.Security;

public sealed class SyncReceiptSigner(ISyncReceiptKeyProvider provider, IClinicClock clock) : ISyncReceiptSigner
{
    public async Task<SignedSyncReceipt> SignAsync(SyncReceiptContent content, CancellationToken cancellationToken)
    {
        var key = await provider.GetActiveAsync(cancellationToken);
        var metadata = key.VerificationKey;
        await RequirePublishedKeyAsync(metadata, cancellationToken);
        content = content with { OccurredUtc = new DateTimeOffset(content.OccurredUtc.UtcTicks - content.OccurredUtc.UtcTicks % 10, TimeSpan.Zero) };
        ValidateSigningWindow(metadata, content.OccurredUtc, clock.UtcNow);
        var payload = SyncReceiptCanonicalJson.Serialize(metadata.KeyId, content);
        var signature = await key.SignEs256Async(payload, cancellationToken);
        VerifyProviderSignature(metadata, payload, signature);
        return new(ReceiptBase64Url.Encode(payload), ReceiptBase64Url.Encode(signature));
    }

    public async Task<IReadOnlyList<SyncReceiptVerificationKey>> GetVerificationKeysAsync(CancellationToken cancellationToken)
    {
        var keys = (await provider.GetVerificationKeysAsync(cancellationToken)).ToArray();
        if (keys.Length == 0 || keys.Select(key => key.KeyId).Distinct(StringComparer.Ordinal).Count() != keys.Length)
            throw new InvalidOperationException("Receipt verification keyset is empty or ambiguous.");
        foreach (var key in keys) ValidateMetadata(key);
        return keys.OrderBy(key => key.KeyId, StringComparer.Ordinal).ToArray();
    }

    private async Task RequirePublishedKeyAsync(SyncReceiptVerificationKey metadata, CancellationToken cancellationToken)
    {
        var keys = await GetVerificationKeysAsync(cancellationToken);
        if (!keys.Contains(metadata)) throw new InvalidOperationException("Active receipt key is not published.");
    }

    private static void ValidateSigningWindow(SyncReceiptVerificationKey key, DateTimeOffset occurred, DateTimeOffset now)
    {
        if (occurred > now || occurred < key.NotBeforeUtc || occurred >= key.ExpiresUtc || now < key.NotBeforeUtc || now >= key.ExpiresUtc)
            throw new InvalidOperationException("Receipt signing key is not valid for the signing instant.");
    }

    internal static void ValidateMetadata(SyncReceiptVerificationKey key)
    {
        if (key is null || string.IsNullOrEmpty(key.KeyId) || key.PublicJwk is null || !ReceiptBase64Url.IsKeyId(key.KeyId) || key.NotBeforeUtc >= key.ExpiresUtc)
            throw new InvalidOperationException("Invalid receipt key metadata.");
        using var publicKey = CreatePublicKey(key);
    }

    private static ECDsa CreatePublicKey(SyncReceiptVerificationKey key)
    {
        if (key.PublicJwk.KeyType != "EC" || key.PublicJwk.Curve != "P-256")
            throw new InvalidOperationException("Receipt verification key must be P-256.");
        return ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = ReceiptBase64Url.DecodeCoordinate(key.PublicJwk.X), Y = ReceiptBase64Url.DecodeCoordinate(key.PublicJwk.Y) }
        });
    }

    private static void VerifyProviderSignature(SyncReceiptVerificationKey key, byte[] payload, byte[] signature)
    {
        using var publicKey = CreatePublicKey(key);
        if (signature.Length != 64 || !publicKey.VerifyData(payload, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            throw new CryptographicException("Receipt signing provider returned an invalid ES256 signature.");
    }
}

internal static class ReceiptBase64Url
{
    internal static string Encode(ReadOnlySpan<byte> data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static bool IsKeyId(string value) =>
        value.Length is > 0 and <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    internal static byte[] DecodeCoordinate(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length != 43 || !value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new InvalidOperationException("Invalid receipt public coordinate encoding.");
        var decoded = Convert.FromBase64String(value.Replace('-', '+').Replace('_', '/') + "=");
        if (decoded.Length != 32 || Encode(decoded) != value)
            throw new InvalidOperationException("Noncanonical receipt public coordinate.");
        return decoded;
    }
}

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Janaki.Contracts;

namespace Janaki.Infrastructure.Security;

// Scope-local immutable snapshot: an operator rotates by replacing external files and restarting the instance.
internal sealed class DevelopmentReceiptKeyProvider(DevelopmentReceiptKeyPaths paths, IClinicClock clock) : ISyncReceiptKeyProvider
{
    private Task<DevelopmentReceiptKeySnapshot>? _snapshot;
    private static readonly JsonSerializerOptions ManifestOptions = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };

    public async Task<ISyncReceiptSigningKey> GetActiveAsync(CancellationToken cancellationToken) =>
        (await GetSnapshotAsync(cancellationToken)).Key;

    public async Task<IReadOnlyList<SyncReceiptVerificationKey>> GetVerificationKeysAsync(CancellationToken cancellationToken) =>
        (await GetSnapshotAsync(cancellationToken)).VerificationKeys;

    private Task<DevelopmentReceiptKeySnapshot> GetSnapshotAsync(CancellationToken ct) =>
        _snapshot ??= LoadAsync(ct);

    private async Task<DevelopmentReceiptKeySnapshot> LoadAsync(CancellationToken ct)
    {
        try
        {
            return await LoadValidatedAsync(ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException or ArgumentException or InvalidOperationException)
        {
            throw new SyncReceiptProviderUnavailableException();
        }
    }

    private async Task<DevelopmentReceiptKeySnapshot> LoadValidatedAsync(CancellationToken ct)
    {
        var json = await ReadBoundedTextAsync(paths.ManifestPath, 65536, ct);
        var manifest = JsonSerializer.Deserialize<DevelopmentReceiptKeyManifest>(json, ManifestOptions);
        var active = ValidateManifest(manifest, clock.UtcNow);
        var encryptedPem = await ReadBoundedTextAsync(paths.EncryptedKeyPath, 16384, ct);
        var password = (await ReadBoundedTextAsync(paths.PasswordFilePath, 4096, ct)).TrimEnd('\r', '\n');
        var signingKey = new DevelopmentReceiptSigningKey(active, encryptedPem, password);
        signingKey.ValidatePrivateKey();
        return new(signingKey, Array.AsReadOnly(manifest!.Keys));
    }

    private static SyncReceiptVerificationKey ValidateManifest(DevelopmentReceiptKeyManifest? manifest, DateTimeOffset now)
    {
        if (manifest?.Keys is not { Length: > 0 and <= 100 } keys || keys.Any(key => key is null) ||
            keys.Select(key => key.KeyId).Distinct(StringComparer.Ordinal).Count() != keys.Length)
            throw new InvalidOperationException("Invalid development receipt key manifest.");
        foreach (var key in keys)
            SyncReceiptSigner.ValidateMetadata(key);
        var active = keys.SingleOrDefault(key => key.KeyId == manifest.ActiveKeyId);
        if (active is null || now < active.NotBeforeUtc || now >= active.ExpiresUtc)
            throw new InvalidOperationException("No valid active development receipt key.");
        return active;
    }

    private static async Task<string> ReadBoundedTextAsync(string path, int maximumBytes, CancellationToken ct)
    {
        var size = new FileInfo(path).Length;
        if (size <= 0 || size > maximumBytes) throw new InvalidOperationException("Invalid development receipt key file.");
        return await File.ReadAllTextAsync(path, ct);
    }
}

internal sealed record DevelopmentReceiptKeyManifest(
    [property: JsonPropertyName("active_key_id")] string ActiveKeyId,
    [property: JsonPropertyName("keys")] SyncReceiptVerificationKey[] Keys);

internal sealed record DevelopmentReceiptKeySnapshot(DevelopmentReceiptSigningKey Key, IReadOnlyList<SyncReceiptVerificationKey> VerificationKeys);

internal sealed class DevelopmentReceiptSigningKey(SyncReceiptVerificationKey metadata, string encryptedPem, string password) : ISyncReceiptSigningKey
{
    public SyncReceiptVerificationKey VerificationKey => metadata;

    internal void ValidatePrivateKey()
    {
        using var key = ECDsa.Create();
        ImportChecked(key);
    }

    public Task<byte[]> SignEs256Async(ReadOnlyMemory<byte> canonicalPayload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var key = ECDsa.Create();
        ImportChecked(key);
        return Task.FromResult(key.SignData(canonicalPayload.Span, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    private void ImportChecked(ECDsa key)
    {
        if (string.IsNullOrEmpty(password)) throw new InvalidOperationException("Development key password required.");
        key.ImportFromEncryptedPem(encryptedPem, password);
        var publicParameters = key.ExportParameters(false);
        var point = publicParameters.Q;
        if (publicParameters.Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value || point.X is null || point.Y is null ||
            ReceiptBase64Url.Encode(point.X) != metadata.PublicJwk.X || ReceiptBase64Url.Encode(point.Y) != metadata.PublicJwk.Y)
            throw new InvalidOperationException("Development key does not match advertised P-256 public key.");
    }
}

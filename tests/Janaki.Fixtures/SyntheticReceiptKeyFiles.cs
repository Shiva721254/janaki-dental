using System.Security.Cryptography;
using System.Text.Json;
using Janaki.Contracts;

namespace Janaki.Fixtures;

public sealed class SyntheticReceiptKeyFiles : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("janaki-synthetic-receipt-");
    private const string Password = "synthetic-fixture-only";
    private string ManifestPath => Path.Combine(_directory.FullName, "manifest.json");
    private string EncryptedKeyPath => Path.Combine(_directory.FullName, "key.pem");
    private string PasswordFilePath => Path.Combine(_directory.FullName, "password.txt");
    private readonly DateTimeOffset _now;
    private readonly SyncReceiptVerificationKey _active;
    private readonly SyncReceiptVerificationKey _old;

    public SyntheticReceiptKeyFiles(DateTimeOffset now)
    {
        _now = now;
        using var active = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var historical = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        _active = Metadata(active, "active", now.AddDays(-1), now.AddDays(1));
        _old = Metadata(historical, "historical", now.AddDays(-7), now.AddDays(-1));
        WriteKey(active);
        File.WriteAllText(PasswordFilePath, Password);
        WriteManifest("active", [_active, _old]);
    }

    public IReadOnlyDictionary<string, string?> Settings() => new Dictionary<string, string?>
    {
        ["Janaki:DevelopmentReceiptSigning:Enabled"] = "true",
        ["Janaki:DevelopmentReceiptSigning:ManifestPath"] = ManifestPath,
        ["Janaki:DevelopmentReceiptSigning:EncryptedKeyPath"] = EncryptedKeyPath,
        ["Janaki:DevelopmentReceiptSigning:PasswordFilePath"] = PasswordFilePath
    };

    public void ApplyFault(string fault)
    {
        if (fault == "wrong-password") File.WriteAllText(PasswordFilePath, "wrong-synthetic-password");
        else if (fault == "wrong-key") WriteDifferentKey();
        else if (fault == "duplicate-id") WriteManifest("active", [_active, _active]);
        else if (fault == "missing-active") WriteManifest("missing", [_active, _old]);
        else if (fault == "expired-active") WriteManifest("active", [_active with { ExpiresUtc = _now }, _old]);
        else if (fault == "private-jwk") InjectPrivateJwk();
        else if (fault == "missing-file") File.Delete(EncryptedKeyPath);
        else throw new ArgumentException("Unknown fixture fault.");
    }

    private void WriteDifferentKey()
    {
        using var different = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        WriteKey(different);
    }

    private void InjectPrivateJwk()
    {
        var json = File.ReadAllText(ManifestPath).Replace("\"kty\":\"EC\"", "\"d\":\"synthetic-invalid\",\"kty\":\"EC\"", StringComparison.Ordinal);
        File.WriteAllText(ManifestPath, json);
    }

    private void WriteKey(ECDsa key) => File.WriteAllText(EncryptedKeyPath,
        key.ExportEncryptedPkcs8PrivateKeyPem(Password, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 100000)));

    private void WriteManifest(string active, SyncReceiptVerificationKey[] keys) =>
        File.WriteAllText(ManifestPath, JsonSerializer.Serialize(new { active_key_id = active, keys }));

    public static bool VerifyReceipt(SyncReceiptVerificationKey key, SignedSyncReceipt receipt)
    {
        using var verifier = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = Decode(key.PublicJwk.X), Y = Decode(key.PublicJwk.Y) }
        });
        return verifier.VerifyData(Decode(receipt.Payload), Decode(receipt.Signature), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    private static byte[] Decode(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(base64.PadRight((base64.Length + 3) / 4 * 4, '='));
    }

    private static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static SyncReceiptVerificationKey Metadata(ECDsa key, string id, DateTimeOffset start, DateTimeOffset end)
    {
        var point = key.ExportParameters(false).Q;
        return new(id, new("EC", "P-256", Encode(point.X!), Encode(point.Y!)), start, end);
    }

    public void Dispose()
    {
        File.Delete(ManifestPath);
        File.Delete(EncryptedKeyPath);
        File.Delete(PasswordFilePath);
        _directory.Delete();
    }
}

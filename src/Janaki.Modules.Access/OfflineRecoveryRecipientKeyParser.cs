using System.Security.Cryptography;
using Janaki.Contracts;

namespace Janaki.Modules.Access;

// Candidate profile matches the isolated RSA-OAEP/SHA-256 feasibility proof. No provider is enabled.
internal sealed class OfflineRecoveryRecipientKeyParser : IOfflineRecoveryRecipientKeyParser
{
    public string? Thumbprint(string? base64)
    {
        if (base64 is null || base64.Length is < 400 or > 800) return null;
        try
        {
            return ParseCanonicalKey(base64);
        }
        catch (FormatException)
        {
            return null;
        }
        catch (CryptographicException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string? ParseCanonicalKey(string base64)
    {
        var encoded = Convert.FromBase64String(base64);
        if (!string.Equals(Convert.ToBase64String(encoded), base64, StringComparison.Ordinal)) return null;
        using var rsa = RSA.Create();
        rsa.ImportSubjectPublicKeyInfo(encoded, out var read);
        if (read != encoded.Length || rsa.KeySize != 3072) return null;
        if (!rsa.ExportParameters(false).Exponent!.AsSpan().SequenceEqual(new byte[] { 1, 0, 1 })) return null;
        if (!rsa.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(encoded)) return null;
        return Convert.ToHexString(SHA256.HashData(encoded));
    }
}

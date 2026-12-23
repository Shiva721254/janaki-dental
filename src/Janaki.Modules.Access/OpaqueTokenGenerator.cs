using System.Security.Cryptography;
using System.Text;

namespace Janaki.Modules.Access;

internal static class OpaqueTokenGenerator
{
    public static string GenerateSessionToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public static string HashSecret(string rawValue) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawValue)));

    public static IReadOnlyList<string> GenerateRecoveryCodes(int count)
    {
        var codes = new List<string>(count);
        for (var i = 0; i < count; i++)
        {
            codes.Add(FormatRecoveryCode(RandomNumberGenerator.GetBytes(6)));
        }
        return codes;
    }

    private static string FormatRecoveryCode(byte[] bytes)
    {
        var hex = Convert.ToHexString(bytes);
        return $"{hex[..4]}-{hex[4..8]}-{hex[8..12]}";
    }
}

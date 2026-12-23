using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Janaki.Contracts;

namespace Janaki.Modules.Access;

internal sealed class Rfc6238TotpProvider : ITotpCodeProvider
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const long StepSeconds = 30;

    public string GenerateSecretBase32()
    {
        var bytes = RandomNumberGenerator.GetBytes(20);
        return EncodeBase32(bytes);
    }

    public string GenerateCode(string secretBase32, DateTimeOffset utcNow)
    {
        var key = DecodeBase32(secretBase32);
        var counter = utcNow.ToUnixTimeSeconds() / StepSeconds;
        return ComputeTotp(key, counter);
    }

    public bool TryValidateCode(string secretBase32, string code, DateTimeOffset utcNow, out long matchedStep)
    {
        matchedStep = -1;
        if (string.IsNullOrWhiteSpace(code) || code.Length != 6) return false;
        var key = DecodeBase32(secretBase32);
        var counter = utcNow.ToUnixTimeSeconds() / StepSeconds;
        return TryMatchAnyWindow(key, counter, code, out matchedStep);
    }

    public string BuildOtpAuthUri(string issuer, string username, string secretBase32)
    {
        var encIssuer = Uri.EscapeDataString(issuer);
        var encUser = Uri.EscapeDataString(username);
        return $"otpauth://totp/{encIssuer}:{encUser}?secret={secretBase32}&issuer={encIssuer}&algorithm=SHA256&digits=6&period={StepSeconds}";
    }

    private static bool TryMatchAnyWindow(byte[] key, long counter, string code, out long matchedStep)
    {
        for (var offset = -1; offset <= 1; offset++)
        {
            var candidateStep = counter + offset;
            var expected = ComputeTotp(key, candidateStep);
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(code)))
            {
                matchedStep = candidateStep;
                return true;
            }
        }
        matchedStep = -1;
        return false;
    }

    private static string ComputeTotp(byte[] key, long counter)
    {
        var counterBytes = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian) Array.Reverse(counterBytes);
        var hash = HMACSHA256.HashData(key, counterBytes);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    private static string EncodeBase32(byte[] data)
    {
        var chars = new List<char>(data.Length * 2);
        var buffer = 0;
        var bitsLeft = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bitsLeft += 8;
            DrainBase32Bits(chars, ref buffer, ref bitsLeft);
        }
        return new string(chars.ToArray());
    }

    private static void DrainBase32Bits(List<char> chars, ref int buffer, ref int bitsLeft)
    {
        while (bitsLeft >= 5)
        {
            bitsLeft -= 5;
            chars.Add(Base32Alphabet[(buffer >> bitsLeft) & 0x1F]);
        }
    }

    private static byte[] DecodeBase32(string base32)
    {
        var result = new List<byte>(base32.Length);
        var buffer = 0;
        var bitsLeft = 0;
        foreach (var ch in base32.ToUpperInvariant())
        {
            var value = Base32Alphabet.IndexOf(ch, StringComparison.Ordinal);
            if (value < 0) continue;
            buffer = (buffer << 5) | value;
            bitsLeft += 5;
            DrainDecodedByte(result, ref buffer, ref bitsLeft);
        }
        return result.ToArray();
    }

    private static void DrainDecodedByte(List<byte> result, ref int buffer, ref int bitsLeft)
    {
        if (bitsLeft >= 8)
        {
            bitsLeft -= 8;
            result.Add((byte)((buffer >> bitsLeft) & 0xFF));
        }
    }
}

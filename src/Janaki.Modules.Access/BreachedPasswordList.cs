namespace Janaki.Modules.Access;

internal static class BreachedPasswordList
{
    private const string ClinicBrandToken = "janakidental";
    private const int MinimumUsernameMatchLength = 4;

    private static readonly HashSet<string> Denylist = new(StringComparer.OrdinalIgnoreCase)
    {
        "Password1234!",
        "Password12345!",
        "Password123456!",
        "Password@123",
        "Password@1234",
        "P@ssw0rd1234",
        "P@ssword1234!",
        "Qwerty123456!",
        "Qwerty1234567!",
        "Welcome12345!",
        "Welcome123456!",
        "Admin1234567!",
        "Admin123456789!",
        "Administrator1!",
        "JanakiDental1!",
        "JanakiDental123!",
        "Kathmandu123!",
        "Kathmandu@123",
        "Nepal@123456",
        "DentalClinic1!",
        "DentalClinic123!",
        "ChangeMe1234!",
        "Changeme@1234",
        "LetMeIn12345!",
        "ILoveYou1234!",
        "SuperSecret12!",
        "DefaultPass1!",
        "ClinicAdmin1!",
        "Reception123!",
        "Dentist12345!",
        "Doctor123456!",
        "Passw0rd1234!",
        "Abcdef123456!",
        "TrustNo12345!"
    };

    public static bool IsCompromisedOrTrivial(string password, string? username = null)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            return true;
        }
        if (Denylist.Contains(password.Trim()))
        {
            return true;
        }
        var normalizedPassword = NormalizeAlphanumeric(password);
        return ContainsBrandOrUsername(normalizedPassword, username);
    }

    private static bool ContainsBrandOrUsername(string normalizedPassword, string? username)
    {
        if (normalizedPassword.Contains(ClinicBrandToken, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        var normalizedUser = NormalizeAlphanumeric(username);
        return normalizedUser.Length >= MinimumUsernameMatchLength &&
            normalizedPassword.Contains(normalizedUser, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeAlphanumeric(string? value) =>
        string.IsNullOrEmpty(value)
            ? string.Empty
            : new string([.. value.Where(char.IsLetterOrDigit)]);
}

namespace Janaki.Modules.Access;

internal static class PasswordPolicyValidator
{
    private const int MinimumLength = 12;

    private static readonly HashSet<string> BreachedPasswords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Password12345!",
        "JanakiDental123!",
        "Admin123456789!",
        "Welcome123456!",
        "Qwerty1234567!"
    };

    public static string? Validate(string? password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < MinimumLength)
        {
            return "password_too_short";
        }
        if (BreachedPasswords.Contains(password))
        {
            return "password_breached";
        }
        return HasRequiredCharacterClasses(password) ? null : "password_weak";
    }

    private static bool HasRequiredCharacterClasses(string password) =>
        password.Any(char.IsUpper) &&
        password.Any(char.IsLower) &&
        password.Any(char.IsDigit);
}

namespace Janaki.Modules.Access;

internal static class PasswordPolicyValidator
{
    private const int MinimumLength = 12;

    public static string? Validate(string? password) =>
        Validate(password, username: null);

    public static string? Validate(string? password, string? username)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < MinimumLength)
        {
            return "password_too_short";
        }
        if (BreachedPasswordList.IsCompromisedOrTrivial(password, username))
        {
            throw new ArgumentException("password_breached_or_weak", nameof(password));
        }
        return HasRequiredCharacterClasses(password) ? null : "password_weak";
    }

    private static bool HasRequiredCharacterClasses(string password) =>
        password.Any(char.IsUpper) &&
        password.Any(char.IsLower) &&
        password.Any(char.IsDigit);
}

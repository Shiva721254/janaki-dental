namespace Janaki.Public.Web.Pages;

/// <summary>Published reference details from the existing clinic website, pending clinic approval.</summary>
public static class PublishedClinicReference
{
    // Owner-directed reference: https://janakidentalkathmandu.com/services/ (2026-12-26).
    // Contact details match /contact-us/; daily hours are published on the homepage.
    public const string OpeningHours = "Every day, 09:00–20:00";
    public const string Telephone = "+977 9745610120";
    public const string Email = "info@janakidentalkathmandu.com";
    public const string Location = "Tripureswor, Kathmandu";

    public static IReadOnlyList<string> Services { get; } = Array.AsReadOnly(new[]
    {
        "Root canal treatment",
        "Oral surgery",
        "Cosmetic dentistry",
        "Teeth whitening",
        "Orthodontic treatment",
        "Dental implants"
    });
}

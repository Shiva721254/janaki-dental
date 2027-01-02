namespace Janaki.Public.Web.Pages;

/// <summary>Published reference details from the existing clinic website, pending clinic approval.</summary>
public static class PublishedClinicReference
{
    // Owner-directed reference: https://janakidentalkathmandu.com/services/ (2026-12-26).
    // The telephone number matches /contact-us/ and the daily hours match the homepage.
    // Owner instruction 2027-01-02: keep that telephone number, and use the email address of the new domain.
    public const string OpeningHours = "Every day, 09:00–20:00";
    public const string Telephone = "+977 9745610120";
    public const string TelephoneLink = "tel:+9779745610120";
    public const string Email = "info@janakidental.com";
    public const string Location = "Tripureswor, Kathmandu";

    public static IReadOnlyList<ClinicServiceReference> ServiceCards { get; } = Array.AsReadOnly(new[]
    {
        new ClinicServiceReference("Root canal treatment", "Care for the soft tissue inside an affected tooth.", "root-canal.webp"),
        new ClinicServiceReference("Oral surgery", "Surgical dental care for teeth and surrounding tissues.", "oral-surgery.webp"),
        new ClinicServiceReference("Cosmetic dentistry", "Dental treatment options focused on the appearance of your smile.", "cosmetic-dentistry.webp"),
        new ClinicServiceReference("Teeth whitening", "Options for changing the shade of natural teeth.", "teeth-whitening.webp"),
        new ClinicServiceReference("Orthodontic treatment", "Care focused on the alignment of teeth and the bite.", "orthodontics.webp"),
        new ClinicServiceReference("Dental implants", "Tooth replacement options using an implant-supported restoration.", "dental-implants.webp")
    });

    public static IReadOnlyList<string> Services { get; } =
        Array.AsReadOnly(ServiceCards.Select(service => service.Name).ToArray());
}

public sealed record ClinicServiceReference(string Name, string Description, string PhotoFile);

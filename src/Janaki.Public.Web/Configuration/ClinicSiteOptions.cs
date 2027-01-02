using System.Xml.Linq;

namespace Janaki.Public.Web.Configuration;

public sealed class ClinicSiteOptions
{
    public const string SectionName = "ClinicSite";
    private static readonly string[] PublicRoutes = ["/", "/Treatments", "/Team", "/Contact", "/Privacy", "/Request"];
    private static readonly string[] PublishedRoutes = ["/", "/Treatments", "/Contact", "/Privacy"];
    private static readonly XNamespace SitemapNamespace = "http://www.sitemaps.org/schemas/sitemap/0.9";

    public string ClinicName { get; set; } = "Janaki Dental Clinic (Synthetic Preview)";
    public string CanonicalBaseUrl { get; set; } = "https://preview.janakidental.example";
    public string KathmanduAddress { get; set; } = "Tripureswor, Kathmandu (Synthetic Preview)";
    public string PhoneDisplay { get; set; } = "+977 01-0000000";
    public string OpeningHoursNpt { get; set; } = "Every day, 09:00-20:00 NPT";
    public bool AllowSearchIndexing { get; set; }

    /// <summary>Shows the real public website instead of the labelled preview. Off unless the owner has confirmed the clinic facts.</summary>
    public bool IsPublished { get; set; }
    public bool IsIndexable => IsPublished && AllowSearchIndexing;
    public bool EnableLiveBookingRequests { get; set; }

    public string BuildSitemapXml()
    {
        var baseUrl = CanonicalBaseUrl.TrimEnd('/');
        var entries = (IsPublished ? PublishedRoutes : PublicRoutes).Select(route => BuildUrlElement(baseUrl, route));
        var document = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(SitemapNamespace + "urlset", entries));
        return $"{document.Declaration}\n{document}";
    }

    public string BuildRobotsText() =>
        IsIndexable ? $"User-agent: *\nAllow: /\nSitemap: {CanonicalBaseUrl.TrimEnd('/')}/sitemap.xml\n" : "User-agent: *\nDisallow: /\n";

    private static XElement BuildUrlElement(string baseUrl, string route) =>
        new(SitemapNamespace + "url", new XElement(SitemapNamespace + "loc", $"{baseUrl}{route}"));
}

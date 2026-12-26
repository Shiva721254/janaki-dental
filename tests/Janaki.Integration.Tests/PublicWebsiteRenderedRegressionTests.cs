using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PublicWebsiteRenderedRegressionTests
{
    private static readonly string[] PracticalInformationLabels = ["Services", "Opening hours", "Telephone", "Email", "Location"];
    private const string HeadingPattern = @"<h1\b[^>]*>([^<]+)</h1>";

    [Theory]
    [InlineData("/", "Home", "Your smile deserves care.")]
    [InlineData("/Treatments", "Treatments", "Treatments and pricing")]
    [InlineData("/Team", "Team", "Our dental team")]
    [InlineData("/Contact", "Contact", "Contact and opening hours")]
    [InlineData("/Privacy", "Privacy", "Privacy in this preview")]
    [InlineData("/Request", "Request a visit", "Request a visit")]
    public async Task RenderedPageHasExpectedTitleAndMainHeading(string route, string title, string heading)
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = CreateClient(factory);
        var html = await client.GetStringAsync(route);
        var main = ReadSingleValue(html, @"<main\b[^>]*\bid=""main""[^>]*>(.*?)</main>");
        Assert.Equal($"{title} · Janaki Dental Clinic", WebUtility.HtmlDecode(ReadSingleValue(html, @"<title>([^<]+)</title>")));
        Assert.Equal(heading, ReadSingleValue(html, HeadingPattern));
        Assert.Equal(heading, ReadSingleValue(main, HeadingPattern));
        Assert.Contains("href=\"#main\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Main navigation\"", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Treatments")]
    [InlineData("/Team")]
    [InlineData("/Contact")]
    [InlineData("/Privacy")]
    [InlineData("/Request")]
    public async Task RenderedLinksPointOnlyToTestedPublicRoutesAndSkipTarget(string route)
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = CreateClient(factory);
        var html = await client.GetStringAsync(route);
        var expected = new[] { "#main", "/", "/Contact", "/Privacy", "/Request", "/Team", "/Treatments" };
        var links = Matches(html, @"<a\b[^>]*\bhref=""([^""]*)""[^>]*>")
            .Select(match => match.Groups[1].Value == "/Index" ? "/" : match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
        Assert.Equal(expected, links);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Treatments")]
    [InlineData("/Team")]
    [InlineData("/Contact")]
    [InlineData("/Privacy")]
    [InlineData("/Request")]
    public async Task RenderedPreviewPreservesNonIndexableMetadata(string route)
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = CreateClient(factory);
        using var response = await client.GetAsync(route);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<html lang=\"en\">", html, StringComparison.Ordinal);
        Assert.Contains("Synthetic", ReadSingleValue(html, @"<meta name=""description"" content=""([^""]+)""\s*/?>"), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("noindex,nofollow", ReadSingleValue(html, @"<meta name=""robots"" content=""([^""]+)""\s*/?>"));
        Assert.Equal("noindex, nofollow", response.Headers.GetValues("X-Robots-Tag").Single());
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Treatments")]
    [InlineData("/Team")]
    [InlineData("/Contact")]
    [InlineData("/Privacy")]
    [InlineData("/Request")]
    public async Task AllPagesRenderApprovedLogoAndNamedHomeLink(string route)
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = CreateClient(factory);
        var html = await client.GetStringAsync(route);
        var link = ReadSingleValue(html, @"<a\b[^>]*\baria-label=""Janaki Dental Clinic home""[^>]*>(.*?)</a>");
        Assert.Contains("src=\"/images/brand/website-header.svg\"", link, StringComparison.Ordinal);
        Assert.Contains("alt=\"\"", link, StringComparison.Ordinal);
        Assert.Contains("href=\"/images/brand/favicon.svg\"", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/images/brand/website-header.svg", "image/svg+xml")]
    [InlineData("/images/brand/favicon.svg", "image/svg+xml")]
    [InlineData("/images/brand/favicon-32.png", "image/png")]
    [InlineData("/css/brand-tokens.css", "text/css")]
    public async Task BrandAssetsAreServedLocallyWithoutPreviewCaching(string path, string mediaType)
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = CreateClient(factory);
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore == true);
        Assert.Equal("noindex, nofollow", response.Headers.GetValues("X-Robots-Tag").Single());
    }

    [Fact]
    public async Task HomepagePrioritisesPracticalInformationWithoutUnverifiedContactLinks()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = CreateClient(factory);
        var html = await client.GetStringAsync("/");
        var section = ReadSingleValue(html, @"<section\b[^>]*\bclass=""visit-guide""[^>]*>(.*?)</section>");
        Assert.Equal(PracticalInformationLabels, Matches(section, @"<dt>([^<]+)</dt>").Select(match => match.Groups[1].Value));
        Assert.Contains("pending confirmation before publication.", section, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"tel:", section, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"mailto:", section, StringComparison.OrdinalIgnoreCase);
        Assert.True(html.IndexOf("class=\"visit-guide\"", StringComparison.Ordinal) < html.IndexOf("class=\"section-block home-journey\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/", "Root canal treatment")]
    [InlineData("/", "Every day, 09:00–20:00")]
    [InlineData("/", "+977 9745610120")]
    [InlineData("/", "info@janakidentalkathmandu.com")]
    [InlineData("/Contact", "Every day, 09:00–20:00")]
    [InlineData("/Contact", "+977 9745610120")]
    [InlineData("/Contact", "info@janakidentalkathmandu.com")]
    [InlineData("/Contact", "Tripureswor, Kathmandu")]
    [InlineData("/Treatments", "Root canal treatment")]
    [InlineData("/Treatments", "Oral surgery")]
    [InlineData("/Treatments", "Cosmetic dentistry")]
    [InlineData("/Treatments", "Teeth whitening")]
    [InlineData("/Treatments", "Orthodontic treatment")]
    [InlineData("/Treatments", "Dental implants")]
    public async Task PreviewDisplaysPublishedReferenceWithoutContactActivation(string route, string value)
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = CreateClient(factory);
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(route));
        Assert.Contains(value, html, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"tel:", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"mailto:", html, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Treatments")]
    public async Task PublishedServicesHaveSixDecorativePhotoCards(string route)
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = CreateClient(factory);
        var html = await client.GetStringAsync(route);
        var gallery = ReadSingleValue(html, @"<section\b[^>]*\bclass=""service-gallery section-block""[^>]*>(.*?)</section>");
        Assert.Equal(Janaki.Public.Web.Pages.PublishedClinicReference.Services, Matches(gallery, @"<h3>([^<]+)</h3>").Select(match => match.Groups[1].Value));
        Assert.Equal(Janaki.Public.Web.Pages.PublishedClinicReference.ServiceCards.Select(service => service.PhotoFile), Matches(gallery, @"<img src=""/images/services/([^""]+)""[^>]*alt=""""[^>]*>").Select(match => match.Groups[1].Value));
        Assert.Equal(Janaki.Public.Web.Pages.PublishedClinicReference.ServiceCards.Select(service => service.Description), Matches(gallery, @"<p class=""service-description"">([^<]+)</p>").Select(match => match.Groups[1].Value));
        Assert.Contains("not clinical photographs or verified treatment outcomes", gallery, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("root-canal.webp")]
    [InlineData("oral-surgery.webp")]
    [InlineData("cosmetic-dentistry.webp")]
    [InlineData("teeth-whitening.webp")]
    [InlineData("orthodontics.webp")]
    [InlineData("dental-implants.webp")]
    public async Task OptimizedServicePhotoIsServedLocally(string file)
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = CreateClient(factory);
        using var response = await client.GetAsync($"/images/services/{file}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.MediaType);
        Assert.InRange((await response.Content.ReadAsByteArrayAsync()).Length, 1, 32_768);
    }

    [Fact]
    public async Task PreviewRobotsFileDisallowsAllPaths()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = CreateClient(factory);
        var robots = await client.GetStringAsync("/robots.txt");
        var lines = robots.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains("User-agent: *", lines);
        Assert.Contains("Disallow: /", lines);
    }

    private static HttpClient CreateClient(WebApplicationFactory<Janaki.Public.Web.Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

    // These bounded expressions inspect the known server-rendered preview markup, not an arbitrary DOM.
    private static IEnumerable<Match> Matches(string html, string pattern) =>
        Regex.Matches(html, pattern, RegexOptions.Singleline | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)).Cast<Match>();

    private static string ReadSingleValue(string html, string pattern) =>
        Assert.Single(Matches(html, pattern)).Groups[1].Value;
}

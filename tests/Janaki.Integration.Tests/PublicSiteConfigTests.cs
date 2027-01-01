using System.Net;
using System.Xml.Linq;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PublicSiteConfigTests
{
    private static readonly string[] ExpectedUrls =
    [
        "https://janakidental.example/",
        "https://janakidental.example/Treatments",
        "https://janakidental.example/Team",
        "https://janakidental.example/Contact",
        "https://janakidental.example/Privacy",
        "https://janakidental.example/Request"
    ];

    [Fact]
    public async Task DefaultConfigurationReturnsNotFoundForSitemap()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = CreateClient(factory);
        using var response = await client.GetAsync("/sitemap.xml");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ExplicitIndexingConfigurationServesXmlSitemapWithAllSixRoutes()
    {
        await using var baseFactory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        await using var factory = CreateIndexableFactory(baseFactory, "https://janakidental.example");
        using var client = CreateClient(factory);
        using var response = await client.GetAsync("/sitemap.xml");
        var body = await response.Content.ReadAsStringAsync();
        var locations = ParseLocations(body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/xml", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(ExpectedUrls, locations);
    }

    private static WebApplicationFactory<Janaki.Public.Web.Program> CreateIndexableFactory(
        WebApplicationFactory<Janaki.Public.Web.Program> factory,
        string canonicalBaseUrl) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ClinicSite:AllowSearchIndexing"] = "true",
                ["ClinicSite:CanonicalBaseUrl"] = canonicalBaseUrl
            })));

    private static HttpClient CreateClient(WebApplicationFactory<Janaki.Public.Web.Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

    private static string[] ParseLocations(string xml)
    {
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        return [.. XDocument.Parse(xml).Descendants(ns + "loc").Select(element => element.Value)];
    }
}

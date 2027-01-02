using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PublishedWebsiteTests
{
    private static readonly string[] PreviewWords =
        ["synthetic", "preview", "fictional", "demo", "pending", "unpublished", "verification"];

    [Theory]
    [InlineData("/")]
    [InlineData("/Treatments")]
    [InlineData("/Contact")]
    [InlineData("/Privacy")]
    public async Task PublishedPagesContainNoPreviewText(string route)
    {
        await using var site = Site(published: true, indexing: true);
        using var client = site.CreateClient();
        var html = await client.GetStringAsync(route);
        Assert.All(PreviewWords, word => Assert.DoesNotContain(word, html, StringComparison.OrdinalIgnoreCase));
        Assert.Contains("href=\"tel:&#x2B;9779745610120\"", html.Replace("tel:+", "tel:&#x2B;", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains($"<link rel=\"canonical\" href=\"https://janakidental.example{route}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<form", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/Team")]
    [InlineData("/Request")]
    [InlineData("/request?handler=Review")]
    public async Task PublishedSiteHidesPagesWithoutRealContent(string route)
    {
        await using var site = Site(published: true, indexing: true);
        using var client = site.CreateClient();
        using var get = await client.GetAsync(route);
        using var post = await client.PostAsync(route, new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
        Assert.DoesNotContain(route.Split('?')[0], await client.GetStringAsync("/"), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task SearchEnginesAreAllowedOnlyWhenPublishedAndSwitchedOn(bool published, bool indexing, bool expected)
    {
        await using var site = Site(published, indexing);
        using var client = site.CreateClient();
        using var home = await client.GetAsync("/");
        var html = await home.Content.ReadAsStringAsync();
        var robots = await client.GetStringAsync("/robots.txt");
        Assert.Equal(expected, !home.Headers.Contains("X-Robots-Tag"));
        Assert.Equal(expected, !html.Contains("noindex", StringComparison.Ordinal));
        Assert.Equal(expected, robots.Contains("Allow: /\nSitemap: https://janakidental.example/sitemap.xml", StringComparison.Ordinal));
        Assert.Equal(!expected, robots.Contains("Disallow: /", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PublishedSitemapListsOnlyAvailablePages()
    {
        await using var site = Site(published: true, indexing: true);
        using var client = site.CreateClient();
        var sitemap = await client.GetStringAsync("/sitemap.xml");
        Assert.Contains("https://janakidental.example/Contact", sitemap, StringComparison.Ordinal);
        Assert.DoesNotContain("/Team", sitemap, StringComparison.Ordinal);
        Assert.DoesNotContain("/Request", sitemap, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PublishedSiteSetsNoCookiesAndKeepsSecurityHeaders()
    {
        await using var site = Site(published: true, indexing: true);
        using var client = site.CreateClient();
        using var home = await client.GetAsync("/");
        using var image = await client.GetAsync("/images/dental-room-concept.jpg");
        Assert.False(home.Headers.Contains("Set-Cookie"));
        Assert.Contains("frame-ancestors 'none'", home.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.True(home.Headers.CacheControl!.NoCache);
        Assert.Equal(TimeSpan.FromHours(1), image.Headers.CacheControl!.MaxAge);
    }

    private static WebApplicationFactory<Janaki.Public.Web.Program> Site(bool published, bool indexing) =>
        new PublishedSiteFactory(published, indexing);

    private sealed class PublishedSiteFactory(bool published, bool indexing) : WebApplicationFactory<Janaki.Public.Web.Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ClinicSite:IsPublished", published.ToString());
            builder.UseSetting("ClinicSite:AllowSearchIndexing", indexing.ToString());
            builder.UseSetting("ClinicSite:CanonicalBaseUrl", "https://janakidental.example");
        }
    }
}

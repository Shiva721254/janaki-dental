using System.Net;
using System.Text.RegularExpressions;
using Janaki.Public.Web.Application;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV13PublicRequestJourneyTests
{
    [Fact]
    public async Task StagingKeepsSyntheticRequestsDisabledEvenWithLocalDemoConfiguration()
    {
        await using var root = new WebApplicationFactory<Janaki.Public.Web.Program>();
        await using var factory = CreateStagingPreview(root);
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        Assert.False(factory.Services.GetRequiredService<IPublicRequestService>().IsAvailable);
        var html = await client.GetStringAsync("/Request");
        AssertDisabledPreview(html);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        await AssertUnavailableReceiptAsync(client, fields);
    }

    [Fact]
    public async Task FreshRequestAfterPrivacyJourneyDoesNotRetainEarlierExample()
    {
        await using var root = new WebApplicationFactory<Janaki.Public.Web.Program>();
        await using var factory = CreateStagingPreview(root);
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        var previousId = Guid.Parse(fields["RequestId"]);
        await AssertUnavailableReceiptAsync(client, fields);
        await AssertPrivacyPageAsync(client, previousId);
        await AssertFreshRequestAsync(client, previousId);
    }

    private static WebApplicationFactory<Janaki.Public.Web.Program> CreateStagingPreview(WebApplicationFactory<Janaki.Public.Web.Program> root) =>
        root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Staging");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PublicSynthetic:ConnectionString"] = "Host=127.0.0.1;Port=1;Database=janaki_public_dev;Username=janaki_public_app"
            }));
        });

    private static async Task AssertUnavailableReceiptAsync(HttpClient client, Dictionary<string, string> fields)
    {
        using var response = await client.PostAsync("/Request", new FormUrlEncodedContent(fields));
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore == true);
        Assert.Contains("Receipt could not be confirmed", html, StringComparison.Ordinal);
        Assert.Contains("no appointment has been booked", html, StringComparison.Ordinal);
        Assert.Equal(fields["RequestId"], ReadInputValue(html, "RequestId"));
        Assert.Equal(fields["PreferredDate"], ReadInputValue(html, "PreferredDate"));
        AssertDisabledPreview(html);
    }

    private static void AssertDisabledPreview(string html)
    {
        Assert.Contains("Request submission is disabled", html, StringComparison.Ordinal);
        Assert.Contains("Example requests are not saved while submission is disabled.", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/Privacy\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Example request received", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Only fictional information is stored.", html, StringComparison.Ordinal);
        Assert.Matches(new Regex("<button\\b[^>]*\\btype=\"submit\"[^>]*\\bdisabled\\b[^>]*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)), html);
    }

    private static async Task AssertPrivacyPageAsync(HttpClient client, Guid previousId)
    {
        var html = await client.GetStringAsync("/Privacy");
        Assert.Contains("Do not enter real personal or health information", html, StringComparison.Ordinal);
        Assert.Contains("does not access clinic records", html, StringComparison.Ordinal);
        Assert.DoesNotContain(previousId.ToString("D"), html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("href=\"/Request\"", html, StringComparison.Ordinal);
    }

    private static async Task AssertFreshRequestAsync(HttpClient client, Guid previousId)
    {
        var html = await client.GetStringAsync("/Request");
        var freshId = Guid.Parse(ReadInputValue(html, "RequestId"));
        Assert.NotEqual(Guid.Empty, freshId);
        Assert.NotEqual(previousId, freshId);
        Assert.Equal(string.Empty, ReadInputValue(html, "PreferredDate"));
        Assert.DoesNotContain("Receipt could not be confirmed", html, StringComparison.Ordinal);
        AssertNoPreviousSelection(html);
        AssertDisabledPreview(html);
    }

    private static void AssertNoPreviousSelection(string html)
    {
        foreach (var value in new[] { "exam-demo", "0000000000", "other" })
        {
            var option = Regex.Match(html, $"<option\\b[^>]*\\bvalue=\"{Regex.Escape(value)}\"[^>]*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
            Assert.True(option.Success);
            Assert.DoesNotContain("selected", option.Value, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static string ReadInputValue(string html, string name)
    {
        var input = Regex.Match(html, $"<input\\b[^>]*\\bname=\"{Regex.Escape(name)}\"[^>]*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        Assert.True(input.Success);
        var value = Regex.Match(input.Value, "\\bvalue=\"([^\"]*)\"", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        return WebUtility.HtmlDecode(value.Groups[1].Value);
    }
}

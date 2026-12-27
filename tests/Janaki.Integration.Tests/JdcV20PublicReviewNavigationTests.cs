using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV20PublicReviewNavigationTests
{
    [Fact]
    public async Task UnreviewedExampleHasLabeledFormWithoutStaleReviewLink()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var html = await client.GetStringAsync("/Request");
        Assert.Matches("<form\\b[^>]*\\bclass=\"request-form\"[^>]*\\baria-labelledby=\"request-choices-heading\"[^>]*>", html);
        Assert.Contains("id=\"request-choices-heading\">Choose fictional request details</h2>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"request-choices-last-review\"", html, StringComparison.Ordinal);
        Assert.Contains("disabled=\"disabled\">Submit example request", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValidReviewOffersReturnLinkWithoutEnablingSubmission()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        var html = await ReviewAsync(client, fields);
        Assert.Contains("id=\"request-review-heading\">Review fictional request</h2>", html, StringComparison.Ordinal);
        Assert.Contains("id=\"request-review-edit\" href=\"#Treatment\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"request-choices-last-review\" href=\"#request-review-heading\"", html, StringComparison.Ordinal);
        Assert.Contains("Any edits here need a new review.", html, StringComparison.Ordinal);
        Assert.Contains("disabled=\"disabled\">Submit example request", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidReReviewDoesNotPresentAPreviousSummary()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        var reviewed = await ReviewAsync(client, fields);
        Assert.Contains("id=\"request-choices-last-review\"", reviewed, StringComparison.Ordinal);
        fields["Treatment"] = "invalid-demo";
        var invalid = await ReviewAsync(client, fields);
        Assert.Contains("id=\"request-errors-heading\"", invalid, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"request-choices-last-review\"", invalid, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"request-review-details\"", invalid, StringComparison.Ordinal);
    }

    private static async Task<string> ReviewAsync(HttpClient client, Dictionary<string, string> fields)
    {
        using var response = await client.PostAsync("/Request?handler=Review", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }
}

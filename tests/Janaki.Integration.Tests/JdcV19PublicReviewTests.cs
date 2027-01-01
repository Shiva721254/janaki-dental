using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV19PublicReviewTests
{
    [Fact]
    public async Task ReviewCanBeEditedAndRecheckedWithSameFictionalRequestId()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        var firstReview = await ReviewAsync(client, fields);
        AssertReview(firstReview, fields["RequestId"], "Consultation (demo)");
        fields["Treatment"] = "cleaning-demo";
        var editedReview = await ReviewAsync(client, fields);
        AssertReview(editedReview, fields["RequestId"], "Cleaning (demo)");
        Assert.DoesNotContain("<dd>Consultation (demo)</dd>", editedReview, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExplicitClearReviewLinkReturnsFreshExample()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        var review = await ReviewAsync(client, fields);
        Assert.Contains("id=\"request-review-clear\" href=\"/Request\"", review, StringComparison.Ordinal);
        var fresh = await client.GetStringAsync("/Request");
        Assert.DoesNotContain("id=\"request-review-details\"", fresh, StringComparison.Ordinal);
        Assert.DoesNotContain(fields["RequestId"], fresh, StringComparison.Ordinal);
        Assert.Contains("disabled=\"disabled\">Submit example request", fresh, StringComparison.Ordinal);
    }

    private static void AssertReview(string html, string requestId, string treatment)
    {
        Assert.Contains("id=\"request-review-edit\" href=\"#Treatment\"", html, StringComparison.Ordinal);
        Assert.Contains("These are the last reviewed choices.", html, StringComparison.Ordinal);
        Assert.Contains($"value=\"{requestId}\"", html, StringComparison.Ordinal);
        Assert.Contains($"<dd>{treatment}</dd>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"request-receipt-details\"", html, StringComparison.Ordinal);
        Assert.Contains("disabled=\"disabled\">Submit example request", html, StringComparison.Ordinal);
    }

    private static async Task<string> ReviewAsync(HttpClient client, Dictionary<string, string> fields)
    {
        using var response = await client.PostAsync("/Request?handler=Review", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }
}

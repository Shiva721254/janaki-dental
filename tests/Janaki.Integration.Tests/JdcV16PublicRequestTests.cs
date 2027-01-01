using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV16PublicRequestTests
{
    [Fact]
    public async Task DisabledPreviewExplainsDatePreferenceWithoutMakingAvailabilityClaim()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var html = await client.GetStringAsync("/Request");
        Assert.Contains("This does not check appointment availability.", html, StringComparison.Ordinal);
        Assert.Contains("aria-describedby=\"request-date-note\"", GetControl(html, "PreferredDate"), StringComparison.Ordinal);
        Assert.DoesNotContain("aria-invalid=\"true\"", html, StringComparison.Ordinal);
        Assert.Contains("Request submission is disabled", html, StringComparison.Ordinal);
        Assert.Contains("disabled=\"disabled\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-describedby=\"request-submission-note\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidFieldsAreIdentifiedWithoutEchoingUnsupportedInput()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        ReplaceWithUnsupportedValues(fields);
        var html = await PostAndReadAsync(client, fields);
        Assert.Contains("id=\"request-errors-heading\"", html, StringComparison.Ordinal);
        AssertInvalidControls(html);
        Assert.DoesNotContain("unsupported-fixture", html, StringComparison.Ordinal);
        Assert.DoesNotContain("2100-01-01", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Example request received", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidContactRetainsSupportedDateAndOnlyIdentifiesContact()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        fields["Contact"] = "unsupported-fixture";
        var html = await PostAndReadAsync(client, fields);
        AssertInvalidControl(html, "Contact", "request-contact-error");
        Assert.DoesNotContain("id=\"request-treatment-error\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"request-date-error\"", html, StringComparison.Ordinal);
        Assert.Contains("value=\"2027-01-15\"", GetControl(html, "PreferredDate"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidRequestIdentifierProvidesRestartWithoutReceipt()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        fields["RequestId"] = "unusable-fixture-id";
        var html = await PostAndReadAsync(client, fields);
        Assert.Contains("Start a new example to recover the request ID.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("unusable-fixture-id", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Example request received", html, StringComparison.Ordinal);
    }

    private static void ReplaceWithUnsupportedValues(Dictionary<string, string> fields)
    {
        fields["Treatment"] = "unsupported-fixture";
        fields["PreferredDate"] = "2100-01-01";
        fields["Contact"] = "unsupported-fixture";
        fields["OnBehalf"] = "unsupported-fixture";
    }

    private static void AssertInvalidControls(string html)
    {
        AssertInvalidControl(html, "Treatment", "request-treatment-error");
        AssertInvalidControl(html, "PreferredDate", "request-date-note request-date-error");
        AssertInvalidControl(html, "Contact", "request-contact-error");
        AssertInvalidControl(html, "OnBehalf", "request-behalf-error");
    }

    private static void AssertInvalidControl(string html, string field, string descriptions)
    {
        var tag = GetControl(html, field);
        Assert.Contains("aria-invalid=\"true\"", tag, StringComparison.Ordinal);
        Assert.Contains($"aria-describedby=\"{descriptions}\"", tag, StringComparison.Ordinal);
        Assert.Contains($"href=\"#{field}\"", html, StringComparison.Ordinal);
    }

    private static string GetControl(string html, string field)
    {
        var tag = Regex.Match(html, $"<(?:input|select)\\b[^>]*id=\"{Regex.Escape(field)}\"[^>]*>",
            RegexOptions.None, TimeSpan.FromSeconds(1));
        Assert.True(tag.Success);
        return tag.Value;
    }

    private static async Task<string> PostAndReadAsync(HttpClient client, Dictionary<string, string> fields)
    {
        using var response = await client.PostAsync("/Request", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }
}

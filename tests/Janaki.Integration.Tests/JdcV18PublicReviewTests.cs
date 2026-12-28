using System.Collections.Concurrent;
using System.Net;
using Janaki.Public.Web.Application;
using Janaki.Public.Web.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV18PublicReviewTests
{
    [Theory]
    [InlineData("exam-demo", "2026-01-01", "0000000000", "other", "Consultation (demo)", "Another person (demo)")]
    [InlineData("cleaning-demo", "2099-12-31", "0000000001", "self", "Cleaning (demo)", "Myself (demo)")]
    public async Task DisabledPreviewCanReviewFictionalSelectionsWithoutReceipt(string treatment, string date, string contact,
        string behalf, string treatmentLabel, string behalfLabel)
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        SetSelections(fields, treatment, date, contact, behalf);
        var html = await ReviewAsync(client, fields);
        AssertSummary(html, treatmentLabel, date, contact, behalfLabel);
        Assert.Contains("Request submission is disabled", html, StringComparison.Ordinal);
        Assert.Contains("disabled=\"disabled\">Submit example request", html, StringComparison.Ordinal);
        AssertNoReceipt(html);
    }

    [Theory]
    [InlineData("Treatment", "unsupported-review-value", "request-treatment-error")]
    [InlineData("PreferredDate", "2100-01-01", "request-date-error")]
    [InlineData("Contact", "<script>unsupported-review-value</script>", "request-contact-error")]
    [InlineData("OnBehalf", "unsupported-review-value", "request-behalf-error")]
    [InlineData("RequestId", "unsupported-review-value", "Start a new example to recover the request ID.")]
    public async Task InvalidReviewDoesNotEchoInputOrDisplaySummary(string field, string unsupported, string error)
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        fields[field] = unsupported;
        var html = await ReviewAsync(client, fields);
        Assert.Contains(error, html, StringComparison.Ordinal);
        Assert.DoesNotContain("unsupported-review-value", html, StringComparison.Ordinal);
        Assert.DoesNotContain("2100-01-01", html, StringComparison.Ordinal);
        AssertNoReviewOrReceipt(html);
    }

    [Fact]
    public async Task ReviewCannotPersistEvenWhenIsolatedFixtureAllowsSubmission()
    {
        using var repository = new ReviewRepository();
        await using var factory = CreateFixtureFactory(repository);
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        var html = await ReviewAsync(client, fields);
        AssertSummary(html, "Consultation (demo)", fields["PreferredDate"], "0000000000", "Another person (demo)");
        AssertNoReceipt(html);
        Assert.Empty(repository.Rows);
        await AssertSubmitAndReplayAsync(client, fields, repository);
    }

    [Fact]
    public async Task ReviewRequiresAntiforgery()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        fields.Remove("__RequestVerificationToken");
        using var response = await client.PostAsync("/Request?handler=Review", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task StartingNewExampleClearsDryRunReview()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        var html = await ReviewAsync(client, fields);
        Assert.Contains("id=\"request-review-details\"", html, StringComparison.Ordinal);
        var fresh = await client.GetStringAsync("/Request");
        AssertNoReviewOrReceipt(fresh);
        Assert.DoesNotContain(fields["RequestId"], fresh, StringComparison.Ordinal);
    }

    private static void SetSelections(Dictionary<string, string> fields, string treatment, string date, string contact, string behalf)
    {
        fields["Treatment"] = treatment;
        fields["PreferredDate"] = date;
        fields["Contact"] = contact;
        fields["OnBehalf"] = behalf;
    }

    private static void AssertSummary(string html, string treatment, string date, string contact, string behalf)
    {
        Assert.Contains("id=\"request-review-details\" aria-labelledby=\"request-review-heading\"", html, StringComparison.Ordinal);
        Assert.Contains($"<dd>{treatment}</dd>", html, StringComparison.Ordinal);
        Assert.Contains($"<dd>{date}</dd>", html, StringComparison.Ordinal);
        Assert.Contains($"<dd>{contact} (demo)</dd>", html, StringComparison.Ordinal);
        Assert.Contains($"<dd>{behalf}</dd>", html, StringComparison.Ordinal);
        Assert.Contains("This review has not saved or sent a request.", html, StringComparison.Ordinal);
        Assert.Contains("action=\"/Request\"", html, StringComparison.Ordinal);
        Assert.Contains("formaction=\"/Request?handler=Review\"", html, StringComparison.Ordinal);
    }

    private static void AssertNoReceipt(string html)
    {
        Assert.DoesNotContain("id=\"request-receipt-heading\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"request-receipt-details\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"request-form\"", html, StringComparison.Ordinal);
    }

    private static void AssertNoReviewOrReceipt(string html)
    {
        AssertNoReceipt(html);
        Assert.DoesNotContain("id=\"request-review-heading\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"request-review-details\"", html, StringComparison.Ordinal);
    }

    private static async Task AssertSubmitAndReplayAsync(HttpClient client, Dictionary<string, string> fields, ReviewRepository repository)
    {
        await PublicWebsitePreviewTests.AssertPostAsync(client, fields, "Example request received");
        await PublicWebsitePreviewTests.AssertPostAsync(client, fields, "No additional example was created.");
        Assert.Single(repository.Rows);
    }

    private static async Task<string> ReviewAsync(HttpClient client, Dictionary<string, string> fields)
    {
        using var response = await client.PostAsync("/Request?handler=Review", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static WebApplicationFactory<Janaki.Public.Web.Program> CreateFixtureFactory(ReviewRepository repository) =>
        new WebApplicationFactory<Janaki.Public.Web.Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPublicRequestRepository>();
                services.AddSingleton<IPublicRequestRepository>(repository);
            }));

    private sealed class ReviewRepository : IPublicRequestRepository, IDisposable
    {
        public ConcurrentDictionary<Guid, SyntheticRequest> Rows { get; } = new();
        public bool IsAvailable => true;

        public Task<RequestOutcome> StoreAsync(SyntheticRequest request, CancellationToken cancellationToken)
        {
            if (Rows.TryAdd(request.RequestId, request)) return Task.FromResult(RequestOutcome.Received);
            return Task.FromResult(Rows[request.RequestId] == request ? RequestOutcome.Replayed : RequestOutcome.Conflict);
        }

        public void Dispose() => Rows.Clear();
    }
}

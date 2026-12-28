using System.Collections.Concurrent;
using System.Net;
using Janaki.Public.Web.Application;
using Janaki.Public.Web.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV17PublicRequestTests
{
    [Theory]
    [InlineData("exam-demo", "Consultation (demo)", "0000000000", "other", "Another person (demo)")]
    [InlineData("cleaning-demo", "Cleaning (demo)", "0000000001", "self", "Myself (demo)")]
    public async Task SuccessfulReceiptShowsOnlyAcceptedFictionalSelections(string treatment, string treatmentLabel, string contact,
        string onBehalf, string behalfLabel)
    {
        using var repository = new ReceiptRepository();
        await using var factory = CreateFixtureFactory(repository);
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        SetSelections(fields, treatment, contact, onBehalf);
        var html = await PostAndReadAsync(client, fields);
        AssertReceipt(html, treatmentLabel, fields["PreferredDate"], contact, behalfLabel);
        Assert.DoesNotContain(fields["RequestId"], html, StringComparison.Ordinal);
        Assert.Single(repository.Rows);
    }

    [Fact]
    public async Task IdenticalReplayKeepsSameReceiptAndDoesNotCreateAnotherExample()
    {
        using var repository = new ReceiptRepository();
        await using var factory = CreateFixtureFactory(repository);
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        var initial = await PostAndReadAsync(client, fields);
        var replay = await PostAndReadAsync(client, fields);
        Assert.DoesNotContain("No additional example was created.", initial, StringComparison.Ordinal);
        Assert.Contains("No additional example was created.", replay, StringComparison.Ordinal);
        AssertReceipt(replay, "Consultation (demo)", "2027-01-15", "0000000000", "Another person (demo)");
        Assert.Single(repository.Rows);
    }

    [Fact]
    public async Task ChangedAnswersUnderReceivedRequestIdDoNotDisplayStaleReceipt()
    {
        using var repository = new ReceiptRepository();
        await using var factory = CreateFixtureFactory(repository);
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        await PublicWebsitePreviewTests.AssertPostAsync(client, fields, "Example request received");
        fields["PreferredDate"] = "2027-01-16";
        var html = await PostAndReadAsync(client, fields);
        Assert.Contains("already has different answers", html, StringComparison.Ordinal);
        AssertNoReceipt(html);
        Assert.Single(repository.Rows);
    }

    [Fact]
    public async Task UnsupportedValuesAfterReceiptAreNotEchoedAndDoNotDisplayStaleReceipt()
    {
        using var repository = new ReceiptRepository();
        await using var factory = CreateFixtureFactory(repository);
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        await PublicWebsitePreviewTests.AssertPostAsync(client, fields, "Example request received");
        fields["Contact"] = "<script>unsupported-receipt-value</script>";
        var html = await PostAndReadAsync(client, fields);
        AssertNoReceipt(html);
        Assert.DoesNotContain("unsupported-receipt-value", html, StringComparison.Ordinal);
        Assert.Single(repository.Rows);
    }

    [Fact]
    public async Task StartingNewExampleAfterReceiptClearsSummaryAndCreatesFreshRequestId()
    {
        using var repository = new ReceiptRepository();
        await using var factory = CreateFixtureFactory(repository);
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        await PublicWebsitePreviewTests.AssertPostAsync(client, fields, "Example request received");
        var html = await client.GetStringAsync("/Request");
        AssertNoReceipt(html);
        Assert.DoesNotContain(fields["RequestId"], html, StringComparison.Ordinal);
        Assert.Single(repository.Rows);
    }

    [Fact]
    public async Task DefaultDisabledPreviewNeverDisplaysReceiptForValidFictionalPost()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        var html = await PostAndReadAsync(client, fields);
        AssertNoReceipt(html);
        Assert.Contains("Request submission is disabled", html, StringComparison.Ordinal);
        Assert.Contains("Receipt could not be confirmed", html, StringComparison.Ordinal);
    }

    private static void SetSelections(Dictionary<string, string> fields, string treatment, string contact, string onBehalf)
    {
        fields["Treatment"] = treatment;
        fields["Contact"] = contact;
        fields["OnBehalf"] = onBehalf;
    }

    private static void AssertReceipt(string html, string treatment, string date, string contact, string behalf)
    {
        Assert.Contains("id=\"request-receipt-details\" aria-labelledby=\"request-receipt-summary-heading\"", html, StringComparison.Ordinal);
        Assert.Contains($"<dd>{treatment}</dd>", html, StringComparison.Ordinal);
        Assert.Contains($"<dd>{date}</dd>", html, StringComparison.Ordinal);
        Assert.Contains($"<dd>{contact} (demo)</dd>", html, StringComparison.Ordinal);
        Assert.Contains($"<dd>{behalf}</dd>", html, StringComparison.Ordinal);
        Assert.Contains("This receipt does not check appointment availability.", html, StringComparison.Ordinal);
        Assert.Contains("No appointment is confirmed, and no contact will be made.", html, StringComparison.Ordinal);
        Assert.Contains("Start another example", html, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"request-form\"", html, StringComparison.Ordinal);
    }

    private static void AssertNoReceipt(string html)
    {
        Assert.DoesNotContain("id=\"request-receipt-details\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"request-receipt-heading\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"request-form\"", html, StringComparison.Ordinal);
    }

    private static async Task<string> PostAndReadAsync(HttpClient client, Dictionary<string, string> fields)
    {
        using var response = await client.PostAsync("/Request", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static WebApplicationFactory<Janaki.Public.Web.Program> CreateFixtureFactory(ReceiptRepository repository) =>
        new WebApplicationFactory<Janaki.Public.Web.Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPublicRequestRepository>();
                services.AddSingleton<IPublicRequestRepository>(repository);
            }));

    private sealed class ReceiptRepository : IPublicRequestRepository, IDisposable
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

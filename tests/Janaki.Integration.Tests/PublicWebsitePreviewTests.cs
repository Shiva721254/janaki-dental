using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using Janaki.Public.Web.Application;
using Janaki.Public.Web.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PublicWebsitePreviewTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/Treatments")]
    [InlineData("/Team")]
    [InlineData("/Contact")]
    [InlineData("/Privacy")]
    [InlineData("/Request")]
    public async Task PublicPagesAreSyntheticAndNotIndexable(string route)
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(route);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Synthetic preview only", html, StringComparison.Ordinal);
        Assert.Contains("noindex", response.Headers.GetValues("X-Robots-Tag").Single(), StringComparison.Ordinal);
        Assert.Contains("Skip to content", html, StringComparison.Ordinal);
        Assert.Contains("id=\"main\" class=\"container\" tabindex=\"-1\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-current=\"page\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HomepageLabelsIllustrativeMediaAndKeepsNavigation()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/");
        Assert.Contains("Your smile deserves", html, StringComparison.Ordinal);
        Assert.Contains("not a photograph of Janaki Dental Clinic", html, StringComparison.Ordinal);
        Assert.Contains("/images/janaki-consultation-concept.jpg", html, StringComparison.Ordinal);
        using var image = await client.GetAsync("/images/janaki-consultation-concept.jpg");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/jpeg", image.Content.Headers.ContentType?.MediaType);
        Assert.InRange((await image.Content.ReadAsByteArrayAsync()).Length, 1, 300_000);
    }

    [Theory]
    [InlineData("Testing", true)]
    [InlineData("Production", false)]
    public void SyntheticConfigurationIsResolvedFromFinalHost(string environment, bool expected)
    {
        using var root = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["PublicSynthetic:ConnectionString"] = "Host=localhost;Database=janaki_public_dev;Username=janaki_public_app" }));
        });
        Assert.Equal(expected, factory.Services.GetRequiredService<IPublicRequestService>().IsAvailable);
    }

    [Fact]
    public async Task DefaultPreviewRemainsUnavailableWithoutConfiguration()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/Request");
        Assert.Contains("Request submission is disabled", html, StringComparison.Ordinal);
        Assert.Contains("Example requests are not saved while submission is disabled.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Only fictional information is stored.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AvailableSyntheticFixtureDescribesFictionalStorage()
    {
        using var repository = new PreviewRepository();
        await using var factory = CreateFixtureFactory(repository);
        using var client = CreateHttpsClient(factory);
        var html = await client.GetStringAsync("/Request");
        Assert.Contains("Only fictional information is stored.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Example requests are not saved while submission is disabled.", html, StringComparison.Ordinal);
        Assert.Empty(repository.Rows);
    }

    [Fact]
    public async Task SyntheticFormUsesAntiForgeryAndIdempotentService()
    {
        using var repository = new PreviewRepository();
        await using var factory = CreateFixtureFactory(repository);
        using var client = CreateHttpsClient(factory);
        var fields = await GetFieldsAsync(client);
        await AssertPostAsync(client, fields, "Example request received");
        await AssertPostAsync(client, fields, "Example request received");
        fields["Treatment"] = "cleaning-demo";
        await AssertPostAsync(client, fields, "already has different answers");
        Assert.Single(repository.Rows);
    }

    [Fact]
    public async Task FormRejectsUnsupportedContactWithoutPersistence()
    {
        using var repository = new PreviewRepository();
        await using var factory = CreateFixtureFactory(repository);
        using var client = CreateHttpsClient(factory);
        var fields = await GetFieldsAsync(client);
        fields["Contact"] = "not-a-fixture";
        await AssertPostAsync(client, fields, "Please select a valid demo");
        Assert.Empty(repository.Rows);
    }

    [Fact]
    public async Task DefaultPreviewRejectsEvenValidSyntheticPost()
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = CreateHttpsClient(factory);
        var fields = await GetFieldsAsync(client);
        await AssertPostAsync(client, fields, "Receipt could not be confirmed");
    }

    [Theory]
    [InlineData("Treatment", "unapproved")]
    [InlineData("PreferredDate", "invalid")]
    [InlineData("OnBehalf", "unapproved")]
    public async Task UnsupportedFixtureFieldsAreRejected(string field, string value)
    {
        using var repository = new PreviewRepository();
        await using var factory = CreateFixtureFactory(repository);
        using var client = CreateHttpsClient(factory);
        var fields = await GetFieldsAsync(client);
        fields[field] = value;
        await AssertPostAsync(client, fields, "Please select a valid demo");
        Assert.Empty(repository.Rows);
    }

    [Fact]
    public async Task FormRejectsMissingAntiForgeryToken()
    {
        using var repository = new PreviewRepository();
        await using var factory = CreateFixtureFactory(repository);
        using var client = CreateHttpsClient(factory);
        var fields = await GetFieldsAsync(client);
        fields.Remove("__RequestVerificationToken");
        using var response = await client.PostAsync("/Request", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(repository.Rows);
    }

    [Fact]
    public async Task UnknownReceiptRetainsSyntheticInput()
    {
        using var repository = new PreviewRepository { Fail = true };
        await using var factory = CreateFixtureFactory(repository);
        using var client = CreateHttpsClient(factory);
        var fields = await GetFieldsAsync(client);
        await AssertPostAsync(client, fields, "Receipt could not be confirmed");
        repository.Fail = false;
        await AssertPostAsync(client, fields, "Example request received");
        Assert.Single(repository.Rows);
    }

    internal static HttpClient CreateHttpsClient(WebApplicationFactory<Janaki.Public.Web.Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    internal static async Task<Dictionary<string, string>> GetFieldsAsync(HttpClient client)
    {
        var html = await client.GetStringAsync("/Request");
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["RequestId"] = ReadField(html, "RequestId"),
            ["__RequestVerificationToken"] = ReadField(html, "__RequestVerificationToken"),
            ["Treatment"] = "exam-demo",
            ["PreferredDate"] = "2027-01-15",
            ["Contact"] = "0000000000",
            ["OnBehalf"] = "other"
        };
    }

    internal static async Task AssertPostAsync(HttpClient client, Dictionary<string, string> fields, string expected)
    {
        using var response = await client.PostAsync("/Request", new FormUrlEncodedContent(fields));
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(expected, html, StringComparison.Ordinal);
    }

    private static string ReadField(string html, string name)
    {
        var tag = Regex.Match(html, $"<input[^>]*name=\"{Regex.Escape(name)}\"[^>]*>", RegexOptions.None, TimeSpan.FromSeconds(1)).Value;
        var match = Regex.Match(tag, "value=\"([^\"]*)\"", RegexOptions.None, TimeSpan.FromSeconds(1));
        Assert.True(match.Success);
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static WebApplicationFactory<Janaki.Public.Web.Program> CreateFixtureFactory(PreviewRepository repository) =>
        new WebApplicationFactory<Janaki.Public.Web.Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPublicRequestRepository>();
                services.AddSingleton<IPublicRequestRepository>(repository);
            }));

    private sealed class PreviewRepository : IPublicRequestRepository, IDisposable
    {
        public ConcurrentDictionary<Guid, SyntheticRequest> Rows { get; } = new();
        public bool IsAvailable => true;
        public bool Fail { get; set; }
        public Task<RequestOutcome> StoreAsync(SyntheticRequest request, CancellationToken cancellationToken)
        {
            if (Fail) return Task.FromResult(RequestOutcome.Unavailable);
            if (Rows.TryAdd(request.RequestId, request)) return Task.FromResult(RequestOutcome.Received);
            return Task.FromResult(Rows[request.RequestId] == request ? RequestOutcome.Replayed : RequestOutcome.Conflict);
        }

        public void Dispose() => Rows.Clear();
    }
}

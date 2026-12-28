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

public sealed class JdcV14PublicRequestAccessibilityTests
{
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisabledSubmitDescribesFictionalStorageBoundary(bool staging)
    {
        await using var root = new WebApplicationFactory<Janaki.Public.Web.Program>();
        await using var factory = root.WithWebHostBuilder(builder => ConfigurePreview(builder, staging));
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var html = await client.GetStringAsync("/Request");
        AssertSubmitAssociation(html, true, "Example requests are not saved while submission is disabled.");
    }

    [Fact]
    public async Task AvailableSyntheticSubmitDescribesFictionalStorageBoundary()
    {
        await using var root = new WebApplicationFactory<Janaki.Public.Web.Program>();
        await using var factory = root.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IPublicRequestRepository>();
            services.AddSingleton<IPublicRequestRepository>(new ReadOnlyAvailableRepository());
        }));
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var html = await client.GetStringAsync("/Request");
        AssertSubmitAssociation(html, false, "Only fictional information is stored.");
    }

    private static void ConfigurePreview(IWebHostBuilder builder, bool staging)
    {
        if (!staging) return;
        builder.UseEnvironment("Staging");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PublicSynthetic:ConnectionString"] = "Host=127.0.0.1;Port=1;Database=janaki_public_dev;Username=janaki_public_app"
        }));
    }

    private static void AssertSubmitAssociation(string html, bool disabled, string expectedNote)
    {
        var notes = Regex.Matches(html, "<p\\b[^>]*\\bid=\"request-submission-note\"[^>]*>.*?</p>", RegexOptions.Singleline, MatchTimeout);
        var note = Assert.Single(notes);
        var button = Regex.Match(html, "<button\\b[^>]*\\btype=\"submit\"[^>]*>", RegexOptions.None, MatchTimeout);
        Assert.True(button.Success);
        Assert.Contains("aria-describedby=\"request-submission-note\"", button.Value, StringComparison.Ordinal);
        Assert.Equal(disabled, Regex.IsMatch(button.Value, "\\bdisabled(?:\\s|=|>)", RegexOptions.None, MatchTimeout));
        Assert.Contains(expectedNote, note.Value, StringComparison.Ordinal);
        Assert.Contains("href=\"/Privacy\"", note.Value, StringComparison.Ordinal);
    }

    private sealed class ReadOnlyAvailableRepository : IPublicRequestRepository
    {
        public bool IsAvailable => true;

        public Task<RequestOutcome> StoreAsync(SyntheticRequest request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("GET-only synthetic accessibility fixture cannot store requests.");
    }
}

using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class ApiSecurityHeadersTests(WebApplicationFactory<Janaki.Clinic.Api.Program> factory)
    : IClassFixture<WebApplicationFactory<Janaki.Clinic.Api.Program>>
{
    [Fact]
    public async Task ApiStatusEndpointReturns200WithMandatoryNoStoreHeaders()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/v1/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStoreHeaders(response);
    }

    [Fact]
    public async Task UnknownApiEndpointReturns404WithMandatoryNoStoreHeaders()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/v1/does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStoreHeaders(response);
    }

    [Fact]
    public async Task PublicWebsiteReturns200AndStaysIsolated()
    {
        await using var publicFactory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = publicFactory.CreateClient();
        var response = await client.GetAsync("/");
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Janaki Dental Clinic", body, StringComparison.Ordinal);
    }

    private static void AssertNoStoreHeaders(HttpResponseMessage response)
    {
        var cacheControl = response.Headers.CacheControl;
        Assert.NotNull(cacheControl);
        Assert.True(cacheControl!.NoStore);
        Assert.True(cacheControl.NoCache);
        Assert.True(cacheControl.MustRevalidate);
        Assert.Contains(response.Headers.Pragma, p => p.Name == "no-cache");
    }
}

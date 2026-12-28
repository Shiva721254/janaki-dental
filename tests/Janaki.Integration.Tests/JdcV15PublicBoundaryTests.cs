using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV15PublicBoundaryTests
{
    [Theory]
    [InlineData("/api/v1/patients?search=Synthetic%20Patient%20A")]
    [InlineData("/api/v1/appointments?clinicDate=2026-12-27")]
    public async Task StandalonePublicHostDoesNotExposeClinicReadEndpoints(string path)
    {
        await using var factory = new WebApplicationFactory<Janaki.Public.Web.Program>();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

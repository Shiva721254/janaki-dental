using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Janaki.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PublicRequestInboxApiTests
{
    private const string BootstrapToken = "public-request-inbox-bootstrap-2026";
    private const string BasePath = "/api/v1/appointments/public-requests";

    [Fact]
    public async Task UnauthenticatedPublicRequestInboxRequestsReturn401WithNoStoreAndPragma()
    {
        await using var factory = CreateTestingFactory();
        using var client = CreateHttpsClient(factory);
        await AssertUnauthorizedNoStoreAsync(client, HttpMethod.Get, BasePath, null);
        await AssertUnauthorizedNoStoreAsync(client, HttpMethod.Post, $"{BasePath}/pull", BuildSyntheticRequest(Guid.NewGuid(), "hash-unauth"));
        await AssertUnauthorizedNoStoreAsync(client, HttpMethod.Post, $"{BasePath}/{Guid.NewGuid()}/review", new { convertedToDraft = true, note = "Unauth" });
    }

    [Fact]
    public async Task AuthenticatedStaffPullsReplaysDetectsTamperingListsAndMarksReviewedAsDraft()
    {
        await using var factory = CreateTestingFactory();
        using var ownerClient = CreateHttpsClient(factory);
        var boot = await BootstrapAndLoginOwnerAsync(factory, ownerClient);
        using var recClient = await CreateAndLoginStaffAsync(factory, ownerClient, boot, "rec.bridge", ClinicRole.Receptionist);
        var request = BuildSyntheticRequest(Guid.NewGuid(), "sha256-synthetic-bridge-001");
        await VerifyPullReplayAndTamperAsync(recClient, request);
        await VerifyListPendingAndReviewAsync(recClient, request.ExternalRequestId);
    }

    private static async Task VerifyPullReplayAndTamperAsync(HttpClient client, PulledPublicRequestInput request)
    {
        var first = await SendWithCsrfAsync(client, HttpMethod.Post, $"{BasePath}/pull", request);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var replay = await SendWithCsrfAsync(client, HttpMethod.Post, $"{BasePath}/pull", request);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var tampered = await SendWithCsrfAsync(client, HttpMethod.Post, $"{BasePath}/pull", request with { PayloadHash = "sha256-tampered-hash" });
        Assert.Equal(HttpStatusCode.Conflict, tampered.StatusCode);
    }

    private static async Task VerifyListPendingAndReviewAsync(HttpClient client, Guid externalRequestId)
    {
        var listResp = await client.GetAsync(BasePath);
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var pending = (await listResp.Content.ReadFromJsonAsync<PulledPublicRequestDto[]>())!;
        Assert.Contains(pending, r => r.ExternalRequestId == externalRequestId && r.Status == PulledRequestStatus.PendingReview);
        var review = await SendWithCsrfAsync(client, HttpMethod.Post, $"{BasePath}/{externalRequestId}/review", new { convertedToDraft = true, note = "Converted to draft" });
        Assert.Equal(HttpStatusCode.OK, review.StatusCode);
        var reviewed = (await review.Content.ReadFromJsonAsync<PulledPublicRequestDto>())!;
        Assert.Equal(PulledRequestStatus.ReviewedAsDraft, reviewed.Status);
    }

    private static async Task AssertUnauthorizedNoStoreAsync(HttpClient client, HttpMethod method, string path, object? body)
    {
        using var req = new HttpRequestMessage(method, path);
        if (body is not null) req.Content = JsonContent.Create(body);
        var resp = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        var cc = resp.Headers.CacheControl?.ToString() ?? string.Empty;
        Assert.Contains("no-store", cc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("no-cache", cc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("must-revalidate", cc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("no-cache", resp.Headers.Pragma.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private static PulledPublicRequestInput BuildSyntheticRequest(Guid id, string hash) => new(
        id, hash, "Synthetic Walk-In", "SCALING-01",
        new DateOnly(2026, 12, 24), "morning",
        new DateTimeOffset(2026, 12, 23, 11, 30, 0, TimeSpan.Zero));

    private static WebApplicationFactory<Janaki.Clinic.Api.Program> CreateTestingFactory() =>
        new WebApplicationFactory<Janaki.Clinic.Api.Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("JANAKI_BOOTSTRAP_TOKEN", BootstrapToken);
            b.ConfigureServices(s => s.AddSingleton<IClinicClock>(new DeterministicClock()));
        });

    private static HttpClient CreateHttpsClient(WebApplicationFactory<Janaki.Clinic.Api.Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

    private static async Task<BootstrapCompletedDto> BootstrapAndLoginOwnerAsync(WebApplicationFactory<Janaki.Clinic.Api.Program> factory, HttpClient ownerClient)
    {
        var req = new BootstrapOwnerRequest(BootstrapToken, "owner.bridge", "Owner", "StrongPass#2026", "ws-br-01", "Desk", true);
        var resp = await SendWithCsrfAsync(ownerClient, HttpMethod.Post, "/api/v1/auth/bootstrap-owner", req);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var boot = (await resp.Content.ReadFromJsonAsync<BootstrapCompletedDto>())!;
        await LoginAsync(factory, ownerClient, boot.Owner, boot.InitialDevice);
        return boot;
    }

    private static async Task<HttpClient> CreateAndLoginStaffAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory, HttpClient ownerClient, BootstrapCompletedDto boot, string username, ClinicRole role)
    {
        var req = new CreateStaffAccountRequest(username, username, "StrongPass#2026", [role], NextTotp(factory, boot.Owner));
        var resp = await SendWithCsrfAsync(ownerClient, HttpMethod.Post, "/api/v1/access/accounts", req);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var staff = (await resp.Content.ReadFromJsonAsync<CreatedStaffAccountDto>())!;
        var client = CreateHttpsClient(factory);
        await LoginAsync(factory, client, staff, boot.InitialDevice);
        return client;
    }

    private static async Task LoginAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory, HttpClient client, CreatedStaffAccountDto staff, DeviceEnrollmentDto device)
    {
        var login = new LoginRequest(staff.Username, "StrongPass#2026", NextTotp(factory, staff), device.DeviceId, device.DeviceCredential);
        Assert.Equal(HttpStatusCode.OK, (await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/auth/login", login)).StatusCode);
    }

    private static string NextTotp(WebApplicationFactory<Janaki.Clinic.Api.Program> factory, CreatedStaffAccountDto staff)
    {
        using var scope = factory.Services.CreateScope();
        var clock = (DeterministicClock)scope.ServiceProvider.GetRequiredService<IClinicClock>();
        clock.AdvanceSeconds(35);
        return scope.ServiceProvider.GetRequiredService<ITotpCodeProvider>().GenerateCode(staff.TotpSecretBase32, clock.UtcNow);
    }

    private static async Task<HttpResponseMessage> SendWithCsrfAsync(HttpClient client, HttpMethod method, string url, object? body)
    {
        var csrfResp = await client.GetAsync("/api/v1/auth/csrf");
        var token = (await csrfResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        using var req = new HttpRequestMessage(method, url);
        req.Headers.Add("X-CSRF-TOKEN", token);
        if (body is not null) req.Content = JsonContent.Create(body);
        return await client.SendAsync(req);
    }

    private sealed class DeterministicClock : IClinicClock
    {
        public DateTimeOffset UtcNow { get; private set; } = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        public string ClinicTimeZoneId => "Asia/Kathmandu";
        public void AdvanceSeconds(int seconds) => UtcNow = UtcNow.AddSeconds(seconds);
        public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) => utcInstant.ToOffset(TimeSpan.FromMinutes(345));
    }
}

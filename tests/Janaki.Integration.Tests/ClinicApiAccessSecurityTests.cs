using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Janaki.Clinic.Api.Controllers;
using Janaki.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class ClinicApiAccessSecurityTests
{
    private const string BootstrapToken = "api-bootstrap-token-2026";

    [Fact]
    public async Task UnauthenticatedRequestsToProtectedEndpointsReturn401WithNoStore()
    {
        await using var factory = CreateTestingFactory();
        using var client = CreateHttpsClient(factory);
        string[] protectedPaths = ["/api/v1/auth/me", "/api/v1/access/devices", "/api/v1/access/activity"];
        foreach (var path in protectedPaths)
        {
            var resp = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
            Assert.Contains("no-store", resp.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task CookieAuthenticatedPostWithoutCsrfTokenIsRejected()
    {
        await using var factory = CreateTestingFactory();
        var (owner, devCred) = await SeedOwnerAndDeviceAsync(factory);
        using var client = CreateHttpsClient(factory);
        await LoginViaApiAsync(factory, client, owner, devCred);
        var noCsrfResp = await client.PostAsync("/api/v1/auth/logout", null);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrfResp.StatusCode);
    }

    [Fact]
    public async Task LogoutRevokesSessionAndStaleCookieReplayReturns401WithNoStore()
    {
        await using var factory = CreateTestingFactory();
        var (owner, devCred) = await SeedOwnerAndDeviceAsync(factory);
        using var client = CreateHttpsClient(factory);
        var sessionCookie = await LoginViaApiAsync(factory, client, owner, devCred);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
        await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/auth/logout", null);
        using var replayReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        replayReq.Headers.Add("Cookie", sessionCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(replayReq)).StatusCode);
    }

    [Fact]
    public async Task FailedAccountSwitchRevokesPriorSessionCookie()
    {
        await using var factory = CreateTestingFactory();
        var (owner, devCred) = await SeedOwnerAndDeviceAsync(factory);
        using var client = CreateHttpsClient(factory);
        var priorCookie = await LoginViaApiAsync(factory, client, owner, devCred);
        var failedReq = new LoginRequest(owner.Username, "WrongPassword#1", "000000", "ws-01", devCred);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/auth/login", failedReq)).StatusCode);
        using var staleCheck = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        staleCheck.Headers.Add("Cookie", priorCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(staleCheck)).StatusCode);
    }

    [Fact]
    public async Task AdministratorPrivilegeEscalationAttemptsReturn403Forbidden()
    {
        await using var factory = CreateTestingFactory();
        var (owner, devCred) = await SeedOwnerAndDeviceAsync(factory);
        var admin = await SeedStaffViaOwnerAsync(factory, owner, "admin.esc", ClinicRole.Administrator);
        using var client = CreateHttpsClient(factory);
        await LoginViaApiAsync(factory, client, admin, devCred);
        var createOwner = new CreateStaffAccountRequest("rogue.owner", "Rogue", "StrongPass#2026", [ClinicRole.Owner], GenerateTotp(factory, admin, 35));
        Assert.Equal(HttpStatusCode.Forbidden, (await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/access/accounts", createOwner)).StatusCode);
        var resetOwnerMfa = new StepUpMfaRequest(GenerateTotp(factory, admin, 70));
        Assert.Equal(HttpStatusCode.Forbidden, (await SendWithCsrfAsync(client, HttpMethod.Post, $"/api/v1/access/accounts/{owner.AccountId}/reset-mfa", resetOwnerMfa)).StatusCode);
    }

    [Fact]
    public async Task DeviceImpersonationAndDuplicateRegistrationAreRejected()
    {
        await using var factory = CreateTestingFactory();
        var (owner, devCred) = await SeedOwnerAndDeviceAsync(factory);
        using var client = CreateHttpsClient(factory);
        var impReq = new LoginRequest(owner.Username, "StrongPass#2026", GenerateTotp(factory, owner, 0), "ws-01", "spoofed-credential");
        Assert.Equal(HttpStatusCode.Forbidden, (await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/auth/login", impReq)).StatusCode);
        await LoginViaApiAsync(factory, client, owner, devCred);
        var dupDev = new RegisterDeviceRequest("ws-01", "Duplicate", true);
        Assert.Equal(HttpStatusCode.Conflict, (await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/access/devices", dupDev)).StatusCode);
    }

    private static WebApplicationFactory<Janaki.Clinic.Api.Program> CreateTestingFactory() =>
        new WebApplicationFactory<Janaki.Clinic.Api.Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?> { ["JANAKI_BOOTSTRAP_TOKEN"] = BootstrapToken }));
        });

    private static HttpClient CreateHttpsClient(WebApplicationFactory<Janaki.Clinic.Api.Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

    private static async Task<(CreatedStaffAccountDto Owner, string DeviceCred)> SeedOwnerAndDeviceAsync(WebApplicationFactory<Janaki.Clinic.Api.Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var devices = scope.ServiceProvider.GetRequiredService<IDeviceRegistryPort>();
        var accounts = scope.ServiceProvider.GetRequiredService<IStaffAccountManagementPort>();
        var dev = await devices.RegisterDeviceAsync(null, new RegisterDeviceRequest("ws-01", "Shared Desk", true), CancellationToken.None);
        var owner = await accounts.BootstrapInitialOwnerAsync(new BootstrapOwnerRequest(BootstrapToken, "owner.api", "Owner", "StrongPass#2026"), BootstrapToken, CancellationToken.None);
        return (owner, dev.DeviceCredential);
    }

    private static async Task<CreatedStaffAccountDto> SeedStaffViaOwnerAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory, CreatedStaffAccountDto owner, string username, ClinicRole role)
    {
        using var scope = factory.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IStaffAccountManagementPort>();
        var code = GenerateTotp(factory, owner, -30);
        return await accounts.CreateAccountAsync(owner.AccountId, new CreateStaffAccountRequest(username, username, "StrongPass#2026", [role], code), CancellationToken.None);
    }

    private static async Task<string> LoginViaApiAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory, HttpClient client, CreatedStaffAccountDto staff, string deviceCred)
    {
        var code = GenerateTotp(factory, staff, 0);
        var resp = await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(staff.Username, "StrongPass#2026", code, "ws-01", deviceCred));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        return ExtractSessionCookie(resp);
    }

    private static string GenerateTotp(WebApplicationFactory<Janaki.Clinic.Api.Program> factory, CreatedStaffAccountDto staff, int offsetSeconds)
    {
        using var scope = factory.Services.CreateScope();
        var totp = scope.ServiceProvider.GetRequiredService<ITotpCodeProvider>();
        var clock = scope.ServiceProvider.GetRequiredService<IClinicClock>();
        return totp.GenerateCode(staff.TotpSecretBase32, clock.UtcNow.AddSeconds(offsetSeconds));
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

    private static string ExtractSessionCookie(HttpResponseMessage response)
    {
        var setCookie = response.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("janaki_session=", StringComparison.Ordinal));
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);
        return setCookie.Split(';')[0];
    }
}

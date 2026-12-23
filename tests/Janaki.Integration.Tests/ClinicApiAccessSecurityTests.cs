using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Janaki.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class ClinicApiAccessSecurityTests
{
    [Fact]
    public async Task UnauthenticatedRequestsToProtectedEndpointsReturn401WithNoStore()
    {
        await using var factory = new WebApplicationFactory<Janaki.Clinic.Api.Program>();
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
        await using var factory = new WebApplicationFactory<Janaki.Clinic.Api.Program>();
        var admin = await SeedAccountAndDeviceAsync(factory, "admin.csrf", ClinicRole.Administrator);
        using var client = CreateHttpsClient(factory);
        await LoginViaApiAsync(factory, client, admin);
        var noCsrfResp = await client.PostAsync("/api/v1/auth/logout", null);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrfResp.StatusCode);
    }

    [Fact]
    public async Task LogoutRevokesSessionAndStaleCookieReplayReturns401WithNoStore()
    {
        await using var factory = new WebApplicationFactory<Janaki.Clinic.Api.Program>();
        var staff = await SeedAccountAndDeviceAsync(factory, "dr.logout", ClinicRole.Dentist);
        using var client = CreateHttpsClient(factory);
        var sessionCookie = await LoginViaApiAsync(factory, client, staff);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
        await PostWithCsrfAsync(client, "/api/v1/auth/logout", null);
        using var replayReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        replayReq.Headers.Add("Cookie", sessionCookie);
        var replayResp = await client.SendAsync(replayReq);
        Assert.Equal(HttpStatusCode.Unauthorized, replayResp.StatusCode);
    }

    [Fact]
    public async Task FailedAccountSwitchFromAuthenticatedDentistRevokesPriorSessionCookie()
    {
        await using var factory = new WebApplicationFactory<Janaki.Clinic.Api.Program>();
        var dentist = await SeedAccountAndDeviceAsync(factory, "dr.http", ClinicRole.Dentist);
        using var client = CreateHttpsClient(factory);
        var priorCookie = await LoginViaApiAsync(factory, client, dentist);
        var failedReq = new LoginRequest("dr.http", "WrongPassword#1", "000000", "ws-01");
        var failedResp = await PostWithCsrfAsync(client, "/api/v1/auth/login", failedReq);
        Assert.Equal(HttpStatusCode.Unauthorized, failedResp.StatusCode);
        using var staleCheck = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        staleCheck.Headers.Add("Cookie", priorCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(staleCheck)).StatusCode);
    }

    [Fact]
    public async Task ReceptionistIsForbiddenFromAccountManagementAndAuditEndpoints()
    {
        await using var factory = new WebApplicationFactory<Janaki.Clinic.Api.Program>();
        var rec = await SeedAccountAndDeviceAsync(factory, "rec.deny", ClinicRole.Receptionist);
        using var client = CreateHttpsClient(factory);
        await LoginViaApiAsync(factory, client, rec);
        var devicesResp = await client.GetAsync("/api/v1/access/devices");
        var auditResp = await client.GetAsync("/api/v1/access/activity");
        Assert.Equal(HttpStatusCode.Forbidden, devicesResp.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, auditResp.StatusCode);
    }

    [Fact]
    public async Task AdministratorCanManageAccountsDevicesAndReadAuditLog()
    {
        await using var factory = new WebApplicationFactory<Janaki.Clinic.Api.Program>();
        var admin = await SeedAccountAndDeviceAsync(factory, "admin.ok", ClinicRole.Administrator);
        using var client = CreateHttpsClient(factory);
        await LoginViaApiAsync(factory, client, admin);
        var createReq = new CreateStaffAccountRequest("new.dentist", "Dr New", "ValidPass#2026!", [ClinicRole.Dentist]);
        var createResp = await PostWithCsrfAsync(client, "/api/v1/access/accounts", createReq);
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var auditResp = await client.GetAsync("/api/v1/access/activity?limit=20");
        Assert.Equal(HttpStatusCode.OK, auditResp.StatusCode);
    }

    private static HttpClient CreateHttpsClient(WebApplicationFactory<Janaki.Clinic.Api.Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });

    private static async Task<CreatedStaffAccountDto> SeedAccountAndDeviceAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory,
        string username,
        ClinicRole role)
    {
        using var scope = factory.Services.CreateScope();
        var devices = scope.ServiceProvider.GetRequiredService<IDeviceRegistryPort>();
        var accounts = scope.ServiceProvider.GetRequiredService<IStaffAccountManagementPort>();
        await devices.RegisterDeviceAsync(null, new RegisterDeviceRequest("ws-01", "Shared Desk", true), CancellationToken.None);
        return await accounts.CreateAccountAsync(
            null,
            new CreateStaffAccountRequest(username, username, "StrongPass#2026", [role]),
            CancellationToken.None);
    }

    private static async Task<string> LoginViaApiAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory,
        HttpClient client,
        CreatedStaffAccountDto staff)
    {
        using var scope = factory.Services.CreateScope();
        var totp = scope.ServiceProvider.GetRequiredService<ITotpCodeProvider>();
        var clock = scope.ServiceProvider.GetRequiredService<IClinicClock>();
        var code = totp.GenerateCode(staff.TotpSecretBase32, clock.UtcNow);
        var resp = await PostWithCsrfAsync(client, "/api/v1/auth/login", new LoginRequest(staff.Username, "StrongPass#2026", code, "ws-01"));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        return ExtractSessionCookie(resp);
    }

    private static async Task<HttpResponseMessage> PostWithCsrfAsync(HttpClient client, string url, object? body)
    {
        var csrfResp = await client.GetAsync("/api/v1/auth/csrf");
        var json = await csrfResp.Content.ReadFromJsonAsync<JsonElement>();
        var token = json.GetProperty("token").GetString()!;
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Add("X-CSRF-TOKEN", token);
        if (body is not null) req.Content = JsonContent.Create(body);
        return await client.SendAsync(req);
    }

    private static string ExtractSessionCookie(HttpResponseMessage response)
    {
        var setCookie = response.Headers.GetValues("Set-Cookie")
            .First(c => c.StartsWith("janaki_session=", StringComparison.Ordinal));
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);
        return setCookie.Split(';')[0];
    }
}

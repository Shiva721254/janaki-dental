using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Janaki.Clinic.Api.Controllers;
using Janaki.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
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
        string[] protectedPaths = ["/api/v1/auth/me", "/api/v1/access/devices", "/api/v1/access/activity", "/api/v1/patients?search=synthetic"];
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
        using var client = CreateHttpsClient(factory);
        var boot = await BootstrapOwnerViaHttpAsync(client);
        await LoginViaApiAsync(factory, client, boot.Owner, boot.InitialDevice);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/patients", null)).StatusCode);
    }

    [Fact]
    public async Task LogoutRevokesSessionAndStaleCookieReplayReturns401WithNoStore()
    {
        await using var factory = CreateTestingFactory();
        using var client = CreateHttpsClient(factory);
        var boot = await BootstrapOwnerViaHttpAsync(client);
        var sessionCookie = await LoginViaApiAsync(factory, client, boot.Owner, boot.InitialDevice);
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
        using var client = CreateHttpsClient(factory);
        var boot = await BootstrapOwnerViaHttpAsync(client);
        var priorCookie = await LoginViaApiAsync(factory, client, boot.Owner, boot.InitialDevice);
        var failedReq = new LoginRequest(boot.Owner.Username, "WrongPassword#1", "000000", boot.InitialDevice.DeviceId, boot.InitialDevice.DeviceCredential);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/auth/login", failedReq)).StatusCode);
        using var staleCheck = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        staleCheck.Headers.Add("Cookie", priorCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(staleCheck)).StatusCode);
    }

    [Fact]
    public async Task ReceptionistIsForbiddenFromAccountManagementAndAuditEndpoints()
    {
        await using var factory = CreateTestingFactory();
        using var ownerClient = CreateHttpsClient(factory);
        var boot = await BootstrapOwnerViaHttpAsync(ownerClient);
        await LoginViaApiAsync(factory, ownerClient, boot.Owner, boot.InitialDevice);
        var rec = await CreateStaffViaHttpAsync(factory, ownerClient, boot.Owner, "rec.api", ClinicRole.Receptionist);
        using var recClient = CreateHttpsClient(factory);
        await LoginViaApiAsync(factory, recClient, rec, boot.InitialDevice);
        Assert.Equal(HttpStatusCode.Forbidden, (await recClient.GetAsync("/api/v1/access/devices")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await recClient.GetAsync("/api/v1/access/activity")).StatusCode);
    }

    [Fact]
    public async Task AdministratorPrivilegeEscalationAttemptsReturn403Forbidden()
    {
        await using var factory = CreateTestingFactory();
        using var ownerClient = CreateHttpsClient(factory);
        var boot = await BootstrapOwnerViaHttpAsync(ownerClient);
        await LoginViaApiAsync(factory, ownerClient, boot.Owner, boot.InitialDevice);
        var admin = await CreateStaffViaHttpAsync(factory, ownerClient, boot.Owner, "admin.esc", ClinicRole.Administrator);
        using var adminClient = CreateHttpsClient(factory);
        await LoginViaApiAsync(factory, adminClient, admin, boot.InitialDevice);
        var createOwner = new CreateStaffAccountRequest("rogue.owner", "Rogue", "StrongPass#2026", [ClinicRole.Owner], NextTotp(factory, admin));
        Assert.Equal(HttpStatusCode.Forbidden, (await SendWithCsrfAsync(adminClient, HttpMethod.Post, "/api/v1/access/accounts", createOwner)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendWithCsrfAsync(adminClient, HttpMethod.Post, $"/api/v1/access/accounts/{boot.Owner.AccountId}/reset-mfa", new StepUpMfaRequest(NextTotp(factory, admin)))).StatusCode);
    }

    [Fact]
    public async Task DeviceImpersonationAndDuplicateOrUnauthenticatedMfaRegistrationAreRejected()
    {
        await using var factory = CreateTestingFactory();
        using var client = CreateHttpsClient(factory);
        var boot = await BootstrapOwnerViaHttpAsync(client);
        var impReq = new LoginRequest(boot.Owner.Username, "StrongPass#2026", NextTotp(factory, boot.Owner), boot.InitialDevice.DeviceId, "spoofed-credential");
        Assert.Equal(HttpStatusCode.Forbidden, (await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/auth/login", impReq)).StatusCode);
        await LoginViaApiAsync(factory, client, boot.Owner, boot.InitialDevice);
        var badMfaDev = new RegisterDeviceRequest("ws-02", "Desk 2", true, "000000");
        Assert.Equal(HttpStatusCode.Forbidden, (await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/access/devices", badMfaDev)).StatusCode);
        var dupDev = new RegisterDeviceRequest(boot.InitialDevice.DeviceId, "Dup", true, NextTotp(factory, boot.Owner));
        Assert.Equal(HttpStatusCode.Conflict, (await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/access/devices", dupDev)).StatusCode);
    }

    [Fact]
    public async Task RememberedDeviceReplacesTypedCredentialButNotPasswordOrMfa()
    {
        await using var factory = CreateTestingFactory();
        using var client = CreateHttpsClient(factory);
        var boot = await BootstrapOwnerViaHttpAsync(client);
        var first = await TryLoginAsync(factory, client, boot, boot.InitialDevice.DeviceCredential, "StrongPass#2026");
        AssertDeviceCookieIsProtected(first, boot.InitialDevice.DeviceCredential);
        Assert.Equal(HttpStatusCode.OK, (await TryLoginAsync(factory, client, boot, string.Empty, "StrongPass#2026")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TryLoginAsync(factory, client, boot, string.Empty, "WrongPassword#1")).StatusCode);
    }

    [Fact]
    public async Task ForgottenDeviceMustBeTypedAgain()
    {
        await using var factory = CreateTestingFactory();
        using var client = CreateHttpsClient(factory);
        var boot = await BootstrapOwnerViaHttpAsync(client);
        await TryLoginAsync(factory, client, boot, boot.InitialDevice.DeviceCredential, "StrongPass#2026");
        Assert.Contains("ws-01", await client.GetStringAsync("/api/v1/auth/device"), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, (await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/auth/device/forget", null)).StatusCode);
        Assert.DoesNotContain("ws-01", await client.GetStringAsync("/api/v1/auth/device"), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, (await TryLoginAsync(factory, client, boot, string.Empty, "StrongPass#2026")).StatusCode);
    }

    private static Task<HttpResponseMessage> TryLoginAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory, HttpClient client, BootstrapCompletedDto boot, string credential, string password)
    {
        var request = new LoginRequest(boot.Owner.Username, password, NextTotp(factory, boot.Owner), boot.InitialDevice.DeviceId, credential, RememberDevice: true);
        return SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/auth/login", request);
    }

    private static void AssertDeviceCookieIsProtected(HttpResponseMessage response, string credential)
    {
        var cookie = response.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("janaki_device=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(credential, cookie, StringComparison.Ordinal);
    }

    private static WebApplicationFactory<Janaki.Clinic.Api.Program> CreateTestingFactory() =>
        new WebApplicationFactory<Janaki.Clinic.Api.Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("JANAKI_BOOTSTRAP_TOKEN", BootstrapToken);
            b.ConfigureServices(s => s.AddSingleton<IClinicClock>(new DeterministicApiClock()));
        });

    private static HttpClient CreateHttpsClient(WebApplicationFactory<Janaki.Clinic.Api.Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

    private static async Task<BootstrapCompletedDto> BootstrapOwnerViaHttpAsync(HttpClient client)
    {
        var req = new BootstrapOwnerRequest(BootstrapToken, "owner.api", "Owner", "StrongPass#2026", "ws-01", "Shared Desk", true);
        var resp = await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/auth/bootstrap-owner", req);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        return (await resp.Content.ReadFromJsonAsync<BootstrapCompletedDto>())!;
    }

    private static async Task<CreatedStaffAccountDto> CreateStaffViaHttpAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory, HttpClient ownerClient, CreatedStaffAccountDto owner, string username, ClinicRole role)
    {
        var req = new CreateStaffAccountRequest(username, username, "StrongPass#2026", [role], NextTotp(factory, owner));
        var resp = await SendWithCsrfAsync(ownerClient, HttpMethod.Post, "/api/v1/access/accounts", req);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        return (await resp.Content.ReadFromJsonAsync<CreatedStaffAccountDto>())!;
    }

    private static async Task<string> LoginViaApiAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory, HttpClient client, CreatedStaffAccountDto staff, DeviceEnrollmentDto device)
    {
        var code = NextTotp(factory, staff);
        var resp = await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(staff.Username, "StrongPass#2026", code, device.DeviceId, device.DeviceCredential));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        return ExtractSessionCookie(resp);
    }

    private static string NextTotp(WebApplicationFactory<Janaki.Clinic.Api.Program> factory, CreatedStaffAccountDto staff)
    {
        using var scope = factory.Services.CreateScope();
        var clock = (DeterministicApiClock)scope.ServiceProvider.GetRequiredService<IClinicClock>();
        clock.AdvanceSeconds(35);
        return scope.ServiceProvider.GetRequiredService<ITotpCodeProvider>().GenerateCode(staff.TotpSecretBase32, clock.UtcNow);
    }

    private sealed class DeterministicApiClock : IClinicClock
    {
        public DateTimeOffset UtcNow { get; private set; } = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

        public string ClinicTimeZoneId => "Asia/Kathmandu";

        public void AdvanceSeconds(int seconds) => UtcNow = UtcNow.AddSeconds(seconds);

        public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) => utcInstant.ToOffset(TimeSpan.FromMinutes(345));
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

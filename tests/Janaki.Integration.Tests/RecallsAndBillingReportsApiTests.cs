using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Janaki.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class RecallsAndBillingReportsApiTests
{
    private const string BootstrapToken = "recalls-billing-reports-bootstrap-2027";
    private const string RecallsPath = "/api/v1/appointments/recalls";
    private const string RangeReportPath = "/api/v1/billing/reports/range?fromDate=2026-12-01&toDate=2026-12-31";
    private static readonly Guid SeededPatientId = Guid.Parse("22222222-3333-4444-5555-666666666666");

    [Fact]
    public async Task UnauthenticatedRecallAndBillingReportRequestsReturn401WithNoStoreAndPragma()
    {
        await using var factory = CreateTestingFactory();
        using var client = CreateHttpsClient(factory);
        await AssertUnauthorizedNoStoreAsync(client, RecallsPath);
        await AssertUnauthorizedNoStoreAsync(client, RangeReportPath);
        await AssertUnauthorizedNoStoreAsync(client, $"/api/v1/billing/patients/{SeededPatientId}/statement");
    }

    [Fact]
    public async Task AuthenticatedStaffManagesRecallsAndRetrievesBillingRangeReportAndPatientStatement()
    {
        await using var factory = CreateTestingFactory();
        using var ownerClient = CreateHttpsClient(factory);
        var boot = await BootstrapAndLoginOwnerAsync(factory, ownerClient);
        using var staffClient = await CreateAndLoginStaffAsync(factory, ownerClient, boot, "rec.reports", ClinicRole.Receptionist);
        await VerifyRecallLifecycleAsync(staffClient, SeededPatientId);
        await VerifyBillingRangeReportAndStatementAsync(staffClient, SeededPatientId);
    }

    private static async Task VerifyRecallLifecycleAsync(HttpClient client, Guid patientId)
    {
        var recallId = Guid.NewGuid();
        var createReq = new CreateRecallReminderRequest(recallId, patientId, new DateOnly(2026, 12, 28), "6-Month Scaling Recall", "Synthetic note");
        var createResp = await SendWithCsrfAsync(client, HttpMethod.Post, RecallsPath, createReq);
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        await VerifyListDueRecallsAsync(client, recallId);
        var updateResp = await SendWithCsrfAsync(client, HttpMethod.Put, $"{RecallsPath}/{recallId}/status", new UpdateRecallStatusRequest(RecallStatus.Contacted, "Called patient"));
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updated = (await updateResp.Content.ReadFromJsonAsync<RecallReminderDto>())!;
        Assert.Equal(RecallStatus.Contacted, updated.Status);
    }

    private static async Task VerifyListDueRecallsAsync(HttpClient client, Guid recallId)
    {
        var listResp = await client.GetAsync($"{RecallsPath}?upToDate=2026-12-31");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var recalls = (await listResp.Content.ReadFromJsonAsync<RecallReminderDto[]>())!;
        Assert.Contains(recalls, r => r.RecallId == recallId && r.Status == RecallStatus.Pending);
    }

    private static async Task VerifyBillingRangeReportAndStatementAsync(HttpClient client, Guid patientId)
    {
        var reportResp = await client.GetAsync(RangeReportPath);
        Assert.Equal(HttpStatusCode.OK, reportResp.StatusCode);
        var report = (await reportResp.Content.ReadFromJsonAsync<BillingRangeReportDto>())!;
        Assert.Equal(new DateOnly(2026, 12, 1), report.FromDate);
        var stmtResp = await client.GetAsync($"/api/v1/billing/patients/{patientId}/statement");
        Assert.Equal(HttpStatusCode.OK, stmtResp.StatusCode);
        var stmt = (await stmtResp.Content.ReadFromJsonAsync<PatientStatementDto>())!;
        Assert.Equal(patientId, stmt.PatientId);
    }

    private static async Task AssertUnauthorizedNoStoreAsync(HttpClient client, string path)
    {
        var resp = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        var cc = resp.Headers.CacheControl?.ToString() ?? string.Empty;
        Assert.Contains("no-store", cc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("no-cache", cc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("must-revalidate", cc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("no-cache", resp.Headers.Pragma.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private static WebApplicationFactory<Janaki.Clinic.Api.Program> CreateTestingFactory() =>
        new WebApplicationFactory<Janaki.Clinic.Api.Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("JANAKI_BOOTSTRAP_TOKEN", BootstrapToken);
            b.ConfigureServices(s =>
            {
                s.AddSingleton<IClinicClock>(new DeterministicClock());
                s.AddSingleton<IClinicTransactionScope>(new InMemoryTestTransaction());
                s.RemoveAll<IPatientSummaryPort>();
                s.AddSingleton<IPatientSummaryPort>(new StubPatientSummaryPort(SeededPatientId));
            });
        });

    private static HttpClient CreateHttpsClient(WebApplicationFactory<Janaki.Clinic.Api.Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

    private static async Task<BootstrapCompletedDto> BootstrapAndLoginOwnerAsync(WebApplicationFactory<Janaki.Clinic.Api.Program> factory, HttpClient ownerClient)
    {
        var req = new BootstrapOwnerRequest(BootstrapToken, "owner.reports", "Owner", "StrongPass#2026", "ws-rep-01", "Desk", true);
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

    private sealed class StubPatientSummaryPort(Guid patientId) : IPatientSummaryPort
    {
        public Task<PatientSummaryDto?> FindAsync(Guid actorAccountId, Guid id, CancellationToken ct) =>
            Task.FromResult(id == patientId ? new PatientSummaryDto(patientId, "JDC-SYN-0002", "Synthetic Recall Patient", true) : null);

        public Task<PatientSummaryDto?> FindForBookingAsync(Guid actorAccountId, Guid id, CancellationToken ct) =>
            FindAsync(actorAccountId, id, ct);
    }
}

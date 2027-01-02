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

public sealed class ClinicalBillingApiTests
{
    private const string BootstrapToken = "clinical-billing-bootstrap-2026";
    private static readonly Guid SeededPatientId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly string ValidSha256 = new('a', 64);

    [Fact]
    public async Task UnauthenticatedClinicalAndBillingRequestsReturn401WithNoStoreAndPragma()
    {
        await using var factory = CreateTestingFactory();
        using var client = CreateHttpsClient(factory);
        string[] paths = [
            $"/api/v1/clinical/patients/{SeededPatientId}/history",
            $"/api/v1/clinical/patients/{SeededPatientId}/visits",
            $"/api/v1/billing/patients/{SeededPatientId}/invoices",
            "/api/v1/billing/summary?clinicDate=2026-12-23"
        ];
        foreach (var path in paths) await AssertUnauthorizedNoStoreAsync(client, path);
    }

    [Fact]
    public async Task ReceptionistDeniedClinicalEndpointsWhileDentistCompletesClinicalWorkflow()
    {
        await using var factory = CreateTestingFactory();
        using var ownerClient = CreateHttpsClient(factory);
        var boot = await BootstrapAndLoginOwnerAsync(factory, ownerClient);
        using var recClient = await CreateAndLoginStaffAsync(factory, ownerClient, boot, "rec.clin", ClinicRole.Receptionist);
        using var denClient = await CreateAndLoginStaffAsync(factory, ownerClient, boot, "den.clin", ClinicRole.Dentist);
        await AssertReceptionistDeniedClinicalAsync(recClient);
        await VerifyFullDentistWorkflowAsync(denClient);
    }

    private static async Task VerifyFullDentistWorkflowAsync(HttpClient denClient)
    {
        await VerifyDentistHistoryAsync(denClient);
        await VerifyDentistChartAsync(denClient);
        var visitId = await VerifyDentistVisitLifecycleAsync(denClient);
        await VerifyDentistPlanAsync(denClient);
        await VerifyDentistImageAsync(denClient, visitId);
    }

    [Fact]
    public async Task BillingInvoicePaymentsReconciliationIdempotencyAndMakerCheckerAdjustment()
    {
        await using var factory = CreateTestingFactory();
        using var ownerClient = CreateHttpsClient(factory);
        var boot = await BootstrapAndLoginOwnerAsync(factory, ownerClient);
        using var recClient = await CreateAndLoginStaffAsync(factory, ownerClient, boot, "rec.bill", ClinicRole.Receptionist);
        using var adminClient = await CreateAndLoginStaffAsync(factory, ownerClient, boot, "adm.bill", ClinicRole.Administrator);
        var invoiceId = await CreateAndIssueInvoiceAsync(recClient);
        await RecordCashWithIdempotencyAsync(recClient, invoiceId);
        var bankPaymentId = await RecordPendingBankAndCheckDueAsync(recClient, invoiceId);
        await ReconcileBankPaymentAndCheckDueAsync(recClient, invoiceId, bankPaymentId);
        await VerifyMakerCheckerAdjustmentAsync(ownerClient, adminClient, invoiceId);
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

    private static async Task AssertReceptionistDeniedClinicalAsync(HttpClient recClient)
    {
        var getResp = await recClient.GetAsync($"/api/v1/clinical/patients/{SeededPatientId}/history");
        Assert.Equal(HttpStatusCode.Forbidden, getResp.StatusCode);
        var histReq = new RecordMedicalHistoryRequest(
            Guid.NewGuid(), SeededPatientId, ClinicalHistoryCategory.Allergies,
            ClinicalHistoryStatus.NoneReported, "None", "Patient intake");
        var postResp = await SendWithCsrfAsync(recClient, HttpMethod.Post, "/api/v1/clinical/history", histReq);
        Assert.Equal(HttpStatusCode.Forbidden, postResp.StatusCode);
    }

    private static async Task VerifyDentistHistoryAsync(HttpClient denClient)
    {
        var histReq = new RecordMedicalHistoryRequest(
            Guid.NewGuid(), SeededPatientId, ClinicalHistoryCategory.Allergies,
            ClinicalHistoryStatus.Present, "Synthetic latex sensitivity", "Intake interview");
        Assert.Equal(HttpStatusCode.Created, (await SendWithCsrfAsync(denClient, HttpMethod.Post, "/api/v1/clinical/history", histReq)).StatusCode);
        var histList = await denClient.GetFromJsonAsync<MedicalHistoryEntryDto[]>($"/api/v1/clinical/patients/{SeededPatientId}/history");
        Assert.Single(histList!);
    }

    private static async Task VerifyDentistChartAsync(HttpClient denClient)
    {
        var chartReq = new RecordDentalChartEntryRequest(
            Guid.NewGuid(), SeededPatientId, 16, "O", ChartFindingKind.Observed, "Caries", "Synthetic occlusal finding");
        Assert.Equal(HttpStatusCode.Created, (await SendWithCsrfAsync(denClient, HttpMethod.Post, "/api/v1/clinical/chart", chartReq)).StatusCode);
        var chartList = await denClient.GetFromJsonAsync<DentalChartEntryDto[]>($"/api/v1/clinical/patients/{SeededPatientId}/chart");
        Assert.Single(chartList!);
    }

    private static async Task<Guid> VerifyDentistVisitLifecycleAsync(HttpClient denClient)
    {
        var visitId = Guid.NewGuid();
        var create = new CreateClinicalVisitRequest(visitId, SeededPatientId, null, "Initial exam", "Scaling", "Draft note");
        Assert.Equal(HttpStatusCode.Created, (await SendWithCsrfAsync(denClient, HttpMethod.Post, "/api/v1/clinical/visits", create)).StatusCode);
        var update = new UpdateClinicalVisitDraftRequest(1, "Updated exam", "Scaling + polish", "Updated draft");
        Assert.Equal(HttpStatusCode.OK, (await SendWithCsrfAsync(denClient, HttpMethod.Put, $"/api/v1/clinical/visits/{visitId}", update)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendWithCsrfAsync(denClient, HttpMethod.Post, $"/api/v1/clinical/visits/{visitId}/finalize", new FinalizeClinicalVisitRequest(2))).StatusCode);
        var amend = new AppendVisitAmendmentRequest(Guid.NewGuid(), "Clarified tooth number", "Updated exam", "Scaling + polish", "Tooth 16 noted");
        Assert.Equal(HttpStatusCode.Created, (await SendWithCsrfAsync(denClient, HttpMethod.Post, $"/api/v1/clinical/visits/{visitId}/amendments", amend)).StatusCode);
        return visitId;
    }

    private static async Task VerifyDentistPlanAsync(HttpClient denClient)
    {
        var planId = Guid.NewGuid();
        var stepId = Guid.NewGuid();
        var planReq = new CreateTreatmentPlanRequest(planId, SeededPatientId, "Synthetic Plan", [new(stepId, 1, null, 16, "Composite", 3500m)]);
        Assert.Equal(HttpStatusCode.Created, (await SendWithCsrfAsync(denClient, HttpMethod.Post, "/api/v1/clinical/plans", planReq)).StatusCode);
        var stepReq = new UpdateTreatmentPlanStepRequest(TreatmentPlanStepStatus.Completed, "Done");
        Assert.Equal(HttpStatusCode.OK, (await SendWithCsrfAsync(denClient, HttpMethod.Put, $"/api/v1/clinical/plans/{planId}/steps/{stepId}", stepReq)).StatusCode);
    }

    private static async Task VerifyDentistImageAsync(HttpClient denClient, Guid visitId)
    {
        var imageId = Guid.NewGuid();
        var imgReq = new RegisterClinicalImageRequest(imageId, SeededPatientId, null, "periapical", "image/png", 1024, ValidSha256, false, "synthetic://xray/01.png");
        Assert.Equal(HttpStatusCode.Created, (await SendWithCsrfAsync(denClient, HttpMethod.Post, "/api/v1/clinical/images", imgReq)).StatusCode);
        var linkReq = new CorrectClinicalImageLinkRequest(visitId, "Attach to visit");
        Assert.Equal(HttpStatusCode.OK, (await SendWithCsrfAsync(denClient, HttpMethod.Put, $"/api/v1/clinical/images/{imageId}/link", linkReq)).StatusCode);
    }

    private static async Task<Guid> CreateAndIssueInvoiceAsync(HttpClient recClient)
    {
        var invoiceId = Guid.NewGuid();
        var createReq = new CreateInvoiceRequest(invoiceId, SeededPatientId, null, [new(Guid.NewGuid(), null, "Root canal", 1, 9000m)]);
        Assert.Equal(HttpStatusCode.Created, (await SendWithCsrfAsync(recClient, HttpMethod.Post, "/api/v1/billing/invoices", createReq)).StatusCode);
        var issued = await SendWithCsrfAsync(recClient, HttpMethod.Post, $"/api/v1/billing/invoices/{invoiceId}/issue", new IssueInvoiceRequest(1));
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var dto = (await issued.Content.ReadFromJsonAsync<InvoiceDto>())!;
        Assert.StartsWith("JDC-SYN-", dto.SerialNumber, StringComparison.Ordinal);
        return invoiceId;
    }

    private static async Task RecordCashWithIdempotencyAsync(HttpClient recClient, Guid invoiceId)
    {
        var cashReq = new RecordPaymentRequest(Guid.NewGuid(), Guid.NewGuid(), "hash-cash-3000", invoiceId, PaymentMethod.Cash, 3000m);
        Assert.Equal(HttpStatusCode.Created, (await SendWithCsrfAsync(recClient, HttpMethod.Post, "/api/v1/billing/payments", cashReq)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendWithCsrfAsync(recClient, HttpMethod.Post, "/api/v1/billing/payments", cashReq)).StatusCode);
        var tamper = cashReq with { PaymentId = Guid.NewGuid(), PayloadHash = "hash-tampered" };
        Assert.Equal(HttpStatusCode.Conflict, (await SendWithCsrfAsync(recClient, HttpMethod.Post, "/api/v1/billing/payments", tamper)).StatusCode);
    }

    private static async Task<Guid> RecordPendingBankAndCheckDueAsync(HttpClient recClient, Guid invoiceId)
    {
        var bankId = Guid.NewGuid();
        var bankReq = new RecordPaymentRequest(bankId, Guid.NewGuid(), "hash-bank-2000", invoiceId, PaymentMethod.BankTransfer, 2000m, "REF-01", "Clinic Bank");
        Assert.Equal(HttpStatusCode.Created, (await SendWithCsrfAsync(recClient, HttpMethod.Post, "/api/v1/billing/payments", bankReq)).StatusCode);
        var inv = (await recClient.GetFromJsonAsync<InvoiceDto>($"/api/v1/billing/invoices/{invoiceId}"))!;
        Assert.Equal(6000m, inv.ConfirmedDueNpr);
        return bankId;
    }

    private static async Task ReconcileBankPaymentAndCheckDueAsync(HttpClient recClient, Guid invoiceId, Guid bankPaymentId)
    {
        var recResp = await SendWithCsrfAsync(recClient, HttpMethod.Post, $"/api/v1/billing/payments/{bankPaymentId}/reconcile", new ReconcilePaymentRequest(true, "Verified statement"));
        Assert.Equal(HttpStatusCode.OK, recResp.StatusCode);
        var inv = (await recClient.GetFromJsonAsync<InvoiceDto>($"/api/v1/billing/invoices/{invoiceId}"))!;
        Assert.Equal(4000m, inv.ConfirmedDueNpr);
    }

    private static async Task VerifyMakerCheckerAdjustmentAsync(HttpClient ownerClient, HttpClient adminClient, Guid invoiceId)
    {
        var adjId = Guid.NewGuid();
        var req = new RequestBillingAdjustmentRequest(adjId, invoiceId, null, BillingAdjustmentType.Discount, 500m, "Synthetic goodwill");
        Assert.Equal(HttpStatusCode.Created, (await SendWithCsrfAsync(ownerClient, HttpMethod.Post, "/api/v1/billing/adjustments", req)).StatusCode);
        var selfApprove = await SendWithCsrfAsync(ownerClient, HttpMethod.Post, $"/api/v1/billing/adjustments/{adjId}/decide", new DecideBillingAdjustmentRequest(true, "Self"));
        Assert.False(selfApprove.IsSuccessStatusCode);
        var secondApprove = await SendWithCsrfAsync(adminClient, HttpMethod.Post, $"/api/v1/billing/adjustments/{adjId}/decide", new DecideBillingAdjustmentRequest(true, "Second approver ok"));
        Assert.Equal(HttpStatusCode.OK, secondApprove.StatusCode);
        var dto = (await secondApprove.Content.ReadFromJsonAsync<BillingAdjustmentDto>())!;
        Assert.Equal(BillingAdjustmentStatus.Approved, dto.Status);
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
        var req = new BootstrapOwnerRequest(BootstrapToken, "owner.cb", "Owner", "StrongPass#2026", "ws-cb-01", "Desk", true);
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
            Task.FromResult(id == patientId ? new PatientSummaryDto(patientId, "JDC-SYN-0001", "Synthetic Patient", true) : null);

        public Task<PatientSummaryDto?> FindForBookingAsync(Guid actorAccountId, Guid id, CancellationToken ct) =>
            FindAsync(actorAccountId, id, ct);
    }
}

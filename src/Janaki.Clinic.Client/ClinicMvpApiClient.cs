using System.Globalization;
using System.Net.Http.Json;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components.WebAssembly.Http;

namespace Janaki.Clinic.Client;

public sealed record StaffSessionView(
    Guid AccountId,
    string Username,
    string DisplayName,
    IReadOnlyCollection<ClinicRole> Roles,
    IReadOnlyCollection<string> Permissions);

public sealed record StaffLoginOutcome(StaffSessionView? Session, string? ErrorMessage);

public sealed class ClinicMvpApiClient(HttpClient http)
{
    private const string CsrfHeaderName = "X-CSRF-TOKEN";

    private sealed record RememberedDevicePayload(string? DeviceId);
    private sealed record CsrfTokenPayload(string? Token);
    private sealed record ApiErrorPayload(string? Error, string? Detail);
    private sealed record LoginResponsePayload(
        Guid AccountId,
        IReadOnlyCollection<ClinicRole> Roles,
        IReadOnlyCollection<string> Permissions);

    public async Task<string?> FetchCsrfTokenAsync(CancellationToken ct)
    {
        using var req = CreateRequest(HttpMethod.Get, "api/v1/auth/csrf");
        using var res = await http.SendAsync(req, ct);
        if (!IsJsonResponse(res)) return null;
        var payload = await res.Content.ReadFromJsonAsync<CsrfTokenPayload>(cancellationToken: ct);
        return string.IsNullOrWhiteSpace(payload?.Token) ? null : payload.Token;
    }

    public async Task<StaffSessionView?> GetCurrentSessionAsync(CancellationToken ct)
    {
        using var req = CreateRequest(HttpMethod.Get, "api/v1/auth/me");
        using var res = await http.SendAsync(req, ct);
        if (!IsJsonResponse(res)) return null;
        return await res.Content.ReadFromJsonAsync<StaffSessionView>(cancellationToken: ct);
    }

    public async Task<string?> GetRememberedDeviceIdAsync(CancellationToken ct)
    {
        using var req = CreateRequest(HttpMethod.Get, "api/v1/auth/device");
        using var res = await http.SendAsync(req, ct);
        if (!IsJsonResponse(res)) return null;
        return (await res.Content.ReadFromJsonAsync<RememberedDevicePayload>(cancellationToken: ct))?.DeviceId;
    }

    public Task ForgetDeviceAsync(CancellationToken ct) => PostEmptyAsync("api/v1/auth/device/forget", ct);

    public async Task<StaffLoginOutcome> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        try { return await SendLoginAsync(request, ct); }
        catch (HttpRequestException)
        {
            return new StaffLoginOutcome(null, "The clinic server cannot be reached. Check the internet connection and try again.");
        }
    }

    public async Task<bool> LogoutAsync(CancellationToken ct)
    {
        try
        {
            var token = await FetchCsrfTokenAsync(ct);
            if (token is null) return false;
            using var req = CreateRequest(HttpMethod.Post, "api/v1/auth/logout", token);
            using var res = await http.SendAsync(req, ct);
            return res.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
    }

    public Task<IReadOnlyList<PatientDetailsDto>> SearchPatientsAsync(string search, CancellationToken ct) =>
        GetListAsync<PatientDetailsDto>($"api/v1/patients?search={Uri.EscapeDataString(search)}", ct);

    public Task<PatientDetailsDto?> CreatePatientAsync(CreatePatientRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<CreatePatientRequest, PatientDetailsDto>("api/v1/patients", req, ct);

    public Task<PatientDetailsDto?> UpdatePatientAsync(Guid patientId, UpdatePatientRequest req, CancellationToken ct) =>
        PutWithCsrfAsync<UpdatePatientRequest, PatientDetailsDto>($"api/v1/patients/{patientId}", req, ct);

    public Task<IReadOnlyList<AppointmentDto>> ListAppointmentsAsync(DateOnly clinicDate, CancellationToken ct) =>
        GetListAsync<AppointmentDto>($"api/v1/appointments?clinicDate={IsoDate(clinicDate)}", ct);

    public Task<AppointmentDto?> CreateAppointmentAsync(CreateAppointmentRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<CreateAppointmentRequest, AppointmentDto>("api/v1/appointments", req, ct);

    public Task<AppointmentDto?> RescheduleAppointmentAsync(Guid appointmentId, RescheduleAppointmentRequest req, CancellationToken ct) =>
        PutWithCsrfAsync<RescheduleAppointmentRequest, AppointmentDto>($"api/v1/appointments/{appointmentId}", req, ct);

    public Task<AppointmentDto?> ChangeAppointmentStatusAsync(Guid appointmentId, ChangeAppointmentStatusRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<ChangeAppointmentStatusRequest, AppointmentDto>($"api/v1/appointments/{appointmentId}/status", req, ct);

    public Task<IReadOnlyList<MedicalHistoryEntryDto>> ListMedicalHistoryAsync(Guid patientId, CancellationToken ct) =>
        GetListAsync<MedicalHistoryEntryDto>($"api/v1/clinical/patients/{patientId}/history", ct);

    public Task<MedicalHistoryEntryDto?> RecordMedicalHistoryAsync(RecordMedicalHistoryRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<RecordMedicalHistoryRequest, MedicalHistoryEntryDto>("api/v1/clinical/history", req, ct);

    public Task<IReadOnlyList<DentalChartEntryDto>> ListDentalChartAsync(Guid patientId, CancellationToken ct) =>
        GetListAsync<DentalChartEntryDto>($"api/v1/clinical/patients/{patientId}/chart", ct);

    public Task<DentalChartEntryDto?> RecordDentalChartAsync(RecordDentalChartEntryRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<RecordDentalChartEntryRequest, DentalChartEntryDto>("api/v1/clinical/chart", req, ct);

    public Task<IReadOnlyList<ClinicalVisitDto>> ListVisitsAsync(Guid patientId, CancellationToken ct) =>
        GetListAsync<ClinicalVisitDto>($"api/v1/clinical/patients/{patientId}/visits", ct);

    public Task<ClinicalVisitDto?> CreateVisitAsync(CreateClinicalVisitRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<CreateClinicalVisitRequest, ClinicalVisitDto>("api/v1/clinical/visits", req, ct);

    public Task<ClinicalVisitDto?> FinalizeVisitAsync(Guid visitId, FinalizeClinicalVisitRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<FinalizeClinicalVisitRequest, ClinicalVisitDto>($"api/v1/clinical/visits/{visitId}/finalize", req, ct);

    public Task<ClinicalVisitDto?> AppendAmendmentAsync(Guid visitId, AppendVisitAmendmentRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<AppendVisitAmendmentRequest, ClinicalVisitDto>($"api/v1/clinical/visits/{visitId}/amendments", req, ct);

    public Task<IReadOnlyList<TreatmentPlanDto>> ListTreatmentPlansAsync(Guid patientId, CancellationToken ct) =>
        GetListAsync<TreatmentPlanDto>($"api/v1/clinical/patients/{patientId}/plans", ct);

    public Task<TreatmentPlanDto?> CreateTreatmentPlanAsync(CreateTreatmentPlanRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<CreateTreatmentPlanRequest, TreatmentPlanDto>("api/v1/clinical/plans", req, ct);

    public Task<TreatmentPlanDto?> UpdatePlanStepAsync(Guid planId, Guid stepId, UpdateTreatmentPlanStepRequest req, CancellationToken ct) =>
        PutWithCsrfAsync<UpdateTreatmentPlanStepRequest, TreatmentPlanDto>($"api/v1/clinical/plans/{planId}/steps/{stepId}", req, ct);

    public Task<IReadOnlyList<ClinicalImageMetadataDto>> ListImagesAsync(Guid patientId, CancellationToken ct) =>
        GetListAsync<ClinicalImageMetadataDto>($"api/v1/clinical/patients/{patientId}/images", ct);

    public Task<ClinicalImageMetadataDto?> CorrectImageLinkAsync(Guid imageId, CorrectClinicalImageLinkRequest req, CancellationToken ct) =>
        PutWithCsrfAsync<CorrectClinicalImageLinkRequest, ClinicalImageMetadataDto>($"api/v1/clinical/images/{imageId}/link", req, ct);

    public Task<IReadOnlyList<InvoiceDto>> ListInvoicesAsync(Guid patientId, CancellationToken ct) =>
        GetListAsync<InvoiceDto>($"api/v1/billing/patients/{patientId}/invoices", ct);

    public Task<InvoiceDto?> CreateInvoiceAsync(CreateInvoiceRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<CreateInvoiceRequest, InvoiceDto>("api/v1/billing/invoices", req, ct);

    public Task<InvoiceDto?> IssueInvoiceAsync(Guid invoiceId, IssueInvoiceRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<IssueInvoiceRequest, InvoiceDto>($"api/v1/billing/invoices/{invoiceId}/issue", req, ct);

    public Task<PaymentDto?> RecordPaymentAsync(RecordPaymentRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<RecordPaymentRequest, PaymentDto>("api/v1/billing/payments", req, ct);

    public Task<PaymentDto?> ReconcilePaymentAsync(Guid paymentId, ReconcilePaymentRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<ReconcilePaymentRequest, PaymentDto>($"api/v1/billing/payments/{paymentId}/reconcile", req, ct);

    public Task<BillingAdjustmentDto?> RequestAdjustmentAsync(RequestBillingAdjustmentRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<RequestBillingAdjustmentRequest, BillingAdjustmentDto>("api/v1/billing/adjustments", req, ct);

    public Task<BillingAdjustmentDto?> DecideAdjustmentAsync(Guid adjustmentId, DecideBillingAdjustmentRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<DecideBillingAdjustmentRequest, BillingAdjustmentDto>($"api/v1/billing/adjustments/{adjustmentId}/decide", req, ct);

    public Task<InvoiceReceiptDto?> GetReceiptAsync(Guid invoiceId, CancellationToken ct) =>
        GetOneAsync<InvoiceReceiptDto>($"api/v1/billing/invoices/{invoiceId}/receipt", ct);

    public Task<IReadOnlyList<DeviceSummaryDto>> ListDevicesAsync(CancellationToken ct) =>
        GetListAsync<DeviceSummaryDto>("api/v1/access/devices", ct);

    public Task BlockDeviceAsync(string deviceId, CancellationToken ct) =>
        PostEmptyAsync($"api/v1/access/devices/{Uri.EscapeDataString(deviceId)}/block", ct);

    public Task<IReadOnlyList<BookableDentistDto>> ListDentistsAsync(CancellationToken ct) =>
        GetListAsync<BookableDentistDto>("api/v1/appointments/dentists", ct);

    public Task<IReadOnlyList<ActivityAuditEntry>> ListActivityAsync(CancellationToken ct) =>
        GetListAsync<ActivityAuditEntry>("api/v1/access/activity?limit=50", ct);

    public Task<IReadOnlyList<PulledPublicRequestDto>> ListVisitRequestsAsync(CancellationToken ct) =>
        GetListAsync<PulledPublicRequestDto>("api/v1/appointments/public-requests", ct);

    public Task<IReadOnlyList<RecallReminderDto>> ListRecallsAsync(DateOnly upTo, CancellationToken ct) =>
        GetListAsync<RecallReminderDto>($"api/v1/appointments/recalls?upToDate={IsoDate(upTo)}", ct);

    public Task<RecallReminderDto?> CreateRecallAsync(CreateRecallReminderRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<CreateRecallReminderRequest, RecallReminderDto>("api/v1/appointments/recalls", req, ct);

    public Task<RecallReminderDto?> UpdateRecallStatusAsync(Guid recallId, UpdateRecallStatusRequest req, CancellationToken ct) =>
        PutWithCsrfAsync<UpdateRecallStatusRequest, RecallReminderDto>($"api/v1/appointments/recalls/{recallId}/status", req, ct);

    public Task<IReadOnlyList<TreatmentDetailDto>> ListTreatmentsAsync(bool includeInactive, CancellationToken ct) =>
        GetListAsync<TreatmentDetailDto>($"api/v1/catalogue/treatments?includeInactive={(includeInactive ? "true" : "false")}", ct);

    public Task<TreatmentDetailDto?> CreateTreatmentAsync(CreateTreatmentRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<CreateTreatmentRequest, TreatmentDetailDto>("api/v1/catalogue/treatments", req, ct);

    public Task<TreatmentDetailDto?> SetTreatmentActiveAsync(TreatmentDetailDto current, bool active, CancellationToken ct) =>
        PostWithCsrfAsync<TreatmentLifecycleRequest, TreatmentDetailDto>(
            $"api/v1/catalogue/treatments/{current.TreatmentId}/{(active ? "reactivate" : "deactivate")}",
            new TreatmentLifecycleRequest(current.RowVersion), ct);

    public Task<BillingDailySummaryDto?> GetDailySummaryAsync(DateOnly day, CancellationToken ct) =>
        GetOneAsync<BillingDailySummaryDto>($"api/v1/billing/summary?clinicDate={IsoDate(day)}", ct);

    public Task<BillingRangeReportDto?> GetRangeReportAsync(DateOnly from, DateOnly to, CancellationToken ct) =>
        GetOneAsync<BillingRangeReportDto>($"api/v1/billing/reports/range?fromDate={IsoDate(from)}&toDate={IsoDate(to)}", ct);

    public Task<ProtectedExportManifestDto?> BuildExportManifestAsync(string stepUpMfaCode, CancellationToken ct) =>
        PostWithCsrfAsync<object, ProtectedExportManifestDto>("api/v1/billing/export-manifest", new { stepUpMfaCode }, ct);

    public Task<CreatedStaffAccountDto?> CreateStaffAccountAsync(CreateStaffAccountRequest req, CancellationToken ct) =>
        PostWithCsrfAsync<CreateStaffAccountRequest, CreatedStaffAccountDto>("api/v1/access/accounts", req, ct);

    private async Task<StaffLoginOutcome> SendLoginAsync(LoginRequest request, CancellationToken ct)
    {
        var token = await FetchCsrfTokenAsync(ct);
        if (token is null) return new StaffLoginOutcome(null, "The clinic server did not answer correctly. Try again.");
        using var req = CreateJsonRequest(HttpMethod.Post, "api/v1/auth/login", request, token);
        using var res = await http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) return new StaffLoginOutcome(null, await ReadErrorMessageAsync(res, ct));
        var session = await ResolveSessionAfterLoginAsync(res, request.Username, ct);
        return new StaffLoginOutcome(session, null);
    }

    private async Task<StaffSessionView?> ResolveSessionAfterLoginAsync(HttpResponseMessage res, string username, CancellationToken ct)
    {
        var me = await GetCurrentSessionAsync(ct);
        if (me is not null) return me;
        var login = await res.Content.ReadFromJsonAsync<LoginResponsePayload>(cancellationToken: ct);
        return login is null ? null : new StaffSessionView(login.AccountId, username, username, login.Roles, login.Permissions);
    }

    private async Task<IReadOnlyList<T>> GetListAsync<T>(string uri, CancellationToken ct)
    {
        using var req = CreateRequest(HttpMethod.Get, uri);
        using var res = await http.SendAsync(req, ct);
        await EnsureSuccessAsync(res, ct);
        return await res.Content.ReadFromJsonAsync<T[]>(cancellationToken: ct) ?? [];
    }

    private async Task<T?> GetOneAsync<T>(string uri, CancellationToken ct)
    {
        using var req = CreateRequest(HttpMethod.Get, uri);
        using var res = await http.SendAsync(req, ct);
        await EnsureSuccessAsync(res, ct);
        return await res.Content.ReadFromJsonAsync<T>(cancellationToken: ct);
    }

    private async Task PostEmptyAsync(string uri, CancellationToken ct)
    {
        var token = await FetchCsrfTokenAsync(ct) ?? throw new InvalidOperationException("The clinic server did not answer correctly. Try again.");
        using var req = CreateRequest(HttpMethod.Post, uri, token);
        using var res = await http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) throw new HttpRequestException(await ReadErrorMessageAsync(res, ct), null, res.StatusCode);
    }

    private static string IsoDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private Task<TOut?> PostWithCsrfAsync<TIn, TOut>(string uri, TIn payload, CancellationToken ct) =>
        SendWithCsrfAsync<TIn, TOut>(HttpMethod.Post, uri, payload, ct);

    private Task<TOut?> PutWithCsrfAsync<TIn, TOut>(string uri, TIn payload, CancellationToken ct) =>
        SendWithCsrfAsync<TIn, TOut>(HttpMethod.Put, uri, payload, ct);

    private async Task<TOut?> SendWithCsrfAsync<TIn, TOut>(HttpMethod method, string uri, TIn payload, CancellationToken ct)
    {
        var token = await FetchCsrfTokenAsync(ct) ?? throw new InvalidOperationException("The clinic server did not answer correctly. Try again.");
        using var req = CreateJsonRequest(method, uri, payload, token);
        using var res = await http.SendAsync(req, ct);
        await EnsureSuccessAsync(res, ct);
        return await res.Content.ReadFromJsonAsync<TOut>(cancellationToken: ct);
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string uri, string? csrfToken = null)
    {
        var req = new HttpRequestMessage(method, uri);
        req.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);
        if (!string.IsNullOrWhiteSpace(csrfToken)) req.Headers.Add(CsrfHeaderName, csrfToken);
        return req;
    }

    private static HttpRequestMessage CreateJsonRequest<TIn>(HttpMethod method, string uri, TIn payload, string csrfToken)
    {
        var req = CreateRequest(method, uri, csrfToken);
        req.Content = JsonContent.Create(payload);
        return req;
    }

    private static bool IsJsonResponse(HttpResponseMessage res) =>
        res.IsSuccessStatusCode
        && string.Equals(res.Content.Headers.ContentType?.MediaType, "application/json", StringComparison.OrdinalIgnoreCase);

    private static async Task EnsureSuccessAsync(HttpResponseMessage res, CancellationToken ct)
    {
        if (IsJsonResponse(res)) return;
        throw new HttpRequestException(await ReadErrorMessageAsync(res, ct), null, res.StatusCode);
    }

    private static async Task<string> ReadErrorMessageAsync(HttpResponseMessage res, CancellationToken ct)
    {
        try
        {
            var err = await res.Content.ReadFromJsonAsync<ApiErrorPayload>(cancellationToken: ct);
            if (!string.IsNullOrWhiteSpace(err?.Detail)) return $"{err.Error}: {err.Detail}";
            if (!string.IsNullOrWhiteSpace(err?.Error)) return $"Authentication/API rejected: {err.Error}";
        }
        catch (Exception) { }
        return $"Clinic API returned HTTP {(int)res.StatusCode}.";
    }
}

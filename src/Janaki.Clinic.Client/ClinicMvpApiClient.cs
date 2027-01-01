using System.Globalization;
using System.Net.Http.Json;
using Janaki.Contracts;

namespace Janaki.Clinic.Client;

public sealed class ClinicMvpApiClient(HttpClient http)
{
    public Task<IReadOnlyList<PatientDetailsDto>> SearchPatientsAsync(string search, CancellationToken ct) =>
        GetListAsync<PatientDetailsDto>($"api/v1/patients?search={Uri.EscapeDataString(search)}", ct);

    public Task<IReadOnlyList<AppointmentDto>> ListAppointmentsAsync(DateOnly clinicDate, CancellationToken ct) =>
        GetListAsync<AppointmentDto>($"api/v1/appointments?clinicDate={clinicDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}", ct);

    public Task<IReadOnlyList<MedicalHistoryEntryDto>> ListMedicalHistoryAsync(Guid patientId, CancellationToken ct) =>
        GetListAsync<MedicalHistoryEntryDto>($"api/v1/clinical/patients/{patientId}/medical-history", ct);

    public Task<MedicalHistoryEntryDto?> RecordMedicalHistoryAsync(RecordMedicalHistoryRequest req, CancellationToken ct) =>
        PostJsonAsync<RecordMedicalHistoryRequest, MedicalHistoryEntryDto>("api/v1/clinical/medical-history", req, ct);

    public Task<IReadOnlyList<DentalChartEntryDto>> ListDentalChartAsync(Guid patientId, CancellationToken ct) =>
        GetListAsync<DentalChartEntryDto>($"api/v1/clinical/patients/{patientId}/dental-chart", ct);

    public Task<DentalChartEntryDto?> RecordDentalChartAsync(RecordDentalChartEntryRequest req, CancellationToken ct) =>
        PostJsonAsync<RecordDentalChartEntryRequest, DentalChartEntryDto>("api/v1/clinical/dental-chart", req, ct);

    public Task<IReadOnlyList<ClinicalVisitDto>> ListVisitsAsync(Guid patientId, CancellationToken ct) =>
        GetListAsync<ClinicalVisitDto>($"api/v1/clinical/patients/{patientId}/visits", ct);

    public Task<ClinicalVisitDto?> CreateVisitAsync(CreateClinicalVisitRequest req, CancellationToken ct) =>
        PostJsonAsync<CreateClinicalVisitRequest, ClinicalVisitDto>("api/v1/clinical/visits", req, ct);

    public Task<ClinicalVisitDto?> FinalizeVisitAsync(Guid visitId, FinalizeClinicalVisitRequest req, CancellationToken ct) =>
        PostJsonAsync<FinalizeClinicalVisitRequest, ClinicalVisitDto>($"api/v1/clinical/visits/{visitId}/finalize", req, ct);

    public Task<ClinicalVisitDto?> AppendAmendmentAsync(Guid visitId, AppendVisitAmendmentRequest req, CancellationToken ct) =>
        PostJsonAsync<AppendVisitAmendmentRequest, ClinicalVisitDto>($"api/v1/clinical/visits/{visitId}/amendments", req, ct);

    public Task<IReadOnlyList<TreatmentPlanDto>> ListTreatmentPlansAsync(Guid patientId, CancellationToken ct) =>
        GetListAsync<TreatmentPlanDto>($"api/v1/clinical/patients/{patientId}/treatment-plans", ct);

    public Task<TreatmentPlanDto?> CreateTreatmentPlanAsync(CreateTreatmentPlanRequest req, CancellationToken ct) =>
        PostJsonAsync<CreateTreatmentPlanRequest, TreatmentPlanDto>("api/v1/clinical/treatment-plans", req, ct);

    public Task<TreatmentPlanDto?> UpdatePlanStepAsync(Guid planId, Guid stepId, UpdateTreatmentPlanStepRequest req, CancellationToken ct) =>
        PostJsonAsync<UpdateTreatmentPlanStepRequest, TreatmentPlanDto>($"api/v1/clinical/treatment-plans/{planId}/steps/{stepId}", req, ct);

    public Task<IReadOnlyList<ClinicalImageMetadataDto>> ListImagesAsync(Guid patientId, CancellationToken ct) =>
        GetListAsync<ClinicalImageMetadataDto>($"api/v1/clinical/patients/{patientId}/images", ct);

    public Task<ClinicalImageMetadataDto?> CorrectImageLinkAsync(Guid imageId, CorrectClinicalImageLinkRequest req, CancellationToken ct) =>
        PostJsonAsync<CorrectClinicalImageLinkRequest, ClinicalImageMetadataDto>($"api/v1/clinical/images/{imageId}/link", req, ct);

    public Task<IReadOnlyList<InvoiceDto>> ListInvoicesAsync(Guid patientId, CancellationToken ct) =>
        GetListAsync<InvoiceDto>($"api/v1/billing/patients/{patientId}/invoices", ct);

    public Task<InvoiceDto?> CreateInvoiceAsync(CreateInvoiceRequest req, CancellationToken ct) =>
        PostJsonAsync<CreateInvoiceRequest, InvoiceDto>("api/v1/billing/invoices", req, ct);

    public Task<InvoiceDto?> IssueInvoiceAsync(Guid invoiceId, IssueInvoiceRequest req, CancellationToken ct) =>
        PostJsonAsync<IssueInvoiceRequest, InvoiceDto>($"api/v1/billing/invoices/{invoiceId}/issue", req, ct);

    public Task<PaymentDto?> RecordPaymentAsync(RecordPaymentRequest req, CancellationToken ct) =>
        PostJsonAsync<RecordPaymentRequest, PaymentDto>("api/v1/billing/payments", req, ct);

    public Task<PaymentDto?> ReconcilePaymentAsync(Guid paymentId, ReconcilePaymentRequest req, CancellationToken ct) =>
        PostJsonAsync<ReconcilePaymentRequest, PaymentDto>($"api/v1/billing/payments/{paymentId}/reconcile", req, ct);

    public Task<BillingAdjustmentDto?> RequestAdjustmentAsync(RequestBillingAdjustmentRequest req, CancellationToken ct) =>
        PostJsonAsync<RequestBillingAdjustmentRequest, BillingAdjustmentDto>("api/v1/billing/adjustments", req, ct);

    public Task<BillingAdjustmentDto?> DecideAdjustmentAsync(Guid adjustmentId, DecideBillingAdjustmentRequest req, CancellationToken ct) =>
        PostJsonAsync<DecideBillingAdjustmentRequest, BillingAdjustmentDto>($"api/v1/billing/adjustments/{adjustmentId}/decide", req, ct);

    public async Task<InvoiceReceiptDto?> GetReceiptAsync(Guid invoiceId, CancellationToken ct)
    {
        using var res = await http.GetAsync($"api/v1/billing/invoices/{invoiceId}/receipt", ct);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<InvoiceReceiptDto>(cancellationToken: ct);
    }

    private async Task<IReadOnlyList<T>> GetListAsync<T>(string uri, CancellationToken ct)
    {
        using var res = await http.GetAsync(uri, ct);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<T[]>(cancellationToken: ct) ?? [];
    }

    private async Task<TOut?> PostJsonAsync<TIn, TOut>(string uri, TIn payload, CancellationToken ct)
    {
        using var res = await http.PostAsJsonAsync(uri, payload, ct);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<TOut>(cancellationToken: ct);
    }
}

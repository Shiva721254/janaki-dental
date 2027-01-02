using System.Net;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;

namespace Janaki.Clinic.Client;

/// <summary>Loads signed-in clinic data. Each part loads on its own, so one refusal never hides the others.</summary>
public partial class ClinicMvpWorkspace
{
    private static readonly TimeSpan NepalOffset = TimeSpan.FromMinutes(345);
    private readonly SortedDictionary<string, string> loadWarnings = new(StringComparer.Ordinal);
    private IReadOnlyList<BookableDentistDto> liveDentists = [];
    private IReadOnlyList<TreatmentDetailDto> liveTreatments = [];
    private IReadOnlyList<RecallReminderDto> liveRecalls = [];
    private IReadOnlyList<PulledPublicRequestDto> liveVisitRequests = [];
    private IReadOnlyList<ActivityAuditEntry> liveActivity = [];
    private BillingDailySummaryDto? liveDailySummary;
    private BillingRangeReportDto? liveRangeReport;
    private ProtectedExportManifestDto? liveExportManifest;
    private bool liveHistoryLoaded;
    private bool authUnavailable;
    private string? rememberedDeviceId;

    private bool CanUseBilling => Can(ClinicPermissions.BillingPaymentWrite) || Can(ClinicPermissions.BillingDiscountOrReversal);

    private string CurrentSessionKey => activeSession?.AccountId.ToString() ?? "practice";

    private IReadOnlyList<RecallReminderDto> ActiveRecalls => liveMode ? liveRecalls : recalls;

    private ProtectedExportManifestDto? ActiveExportManifest => liveMode ? liveExportManifest : activeExportManifest;

    private IReadOnlyList<TreatmentSummaryDto> ActiveTreatments =>
        liveMode ? liveTreatments.Select(ToSummary).ToArray() : catalogueTreatments;

    private IReadOnlyList<TreatmentSummaryDto> BookableTreatments =>
        liveMode ? ActiveTreatments.Where(t => t.IsActive).ToArray() : [];

    private IReadOnlyList<AppointmentManagerPanel.PublicVisitRequestDraft> ActiveVisitRequests =>
        liveMode ? liveVisitRequests.Select(ToDraft).ToArray() : store.VisitRequests;

    private IReadOnlyList<AdminSummaryPanel.AuditTrailEntry> ActiveAuditTrail =>
        liveMode ? liveActivity.Select(ToAuditEntry).ToArray() : auditEvents;

    private AllergySummary? ActiveAllergy
    {
        get
        {
            if (SelectedPatient is null || !Can(ClinicPermissions.ClinicalRead)) return null;
            if (liveMode && !liveHistoryLoaded) return AllergySummary.Unavailable;
            return AllergySummary.From(PatientHistory);
        }
    }

    private bool Can(string permission) => !liveMode || activeSession?.Permissions.Contains(permission) == true;

    private static string AllergyCss(AllergyState state) => state switch
    {
        AllergyState.Present => "is-present",
        AllergyState.NoneReported => "is-clear",
        _ => "is-unknown"
    };

    private void StartLiveDates()
    {
        clinicDate = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(NepalOffset).DateTime);
        reportFromDate = clinicDate.AddDays(-30);
        reportToDate = clinicDate;
    }

    private async Task LoadLiveWorkspaceDataAsync()
    {
        isBusy = true;
        loadWarnings.Clear();
        try
        {
            await LoadLivePatientsAsync();
            await LoadLiveAppointmentsAsync();
            await LoadLiveReferenceDataAsync();
            await LoadSelectedPatientLiveDataAsync();
        }
        finally { isBusy = false; }
    }

    private async Task LoadLiveReferenceDataAsync()
    {
        await LoadPartAsync("Dentists", Can(ClinicPermissions.AppointmentsWrite), async () => liveDentists = await ApiClient.ListDentistsAsync(CancellationToken.None));
        await LoadLiveTreatmentsAsync();
        await LoadLiveRecallsAsync();
        await LoadPartAsync("Website requests", Can(ClinicPermissions.AppointmentsRead), async () => liveVisitRequests = await ApiClient.ListVisitRequestsAsync(CancellationToken.None));
        await LoadPartAsync("Devices", Can(ClinicPermissions.AccessAccountsManage), async () => liveDevices = await ApiClient.ListDevicesAsync(CancellationToken.None));
        await LoadLiveActivityAsync();
        await LoadLiveReportsAsync();
    }

    private Task LoadLivePatientsAsync() => LoadPartAsync("Patients", true, async () =>
    {
        var previous = SelectedPatient;
        var rows = await ApiClient.SearchPatientsAsync(string.Empty, CancellationToken.None);
        livePatients = KeepSelected(rows, previous?.PatientId.ToString() == selectedPatientIdString ? previous : null);
        if (livePatients.All(p => p.PatientId.ToString() != selectedPatientIdString))
            selectedPatientIdString = livePatients.Count == 0 ? string.Empty : livePatients[0].PatientId.ToString();
    });

    /// <summary>A patient found by a register search stays open when the first page of patients is reloaded.</summary>
    private static IReadOnlyList<PatientDetailsDto> KeepSelected(IReadOnlyList<PatientDetailsDto> rows, PatientDetailsDto? selected) =>
        selected is null || rows.Any(p => p.PatientId == selected.PatientId) ? rows : [.. rows, selected];

    private Task HandleSearchRegisterAsync(string search) => RunPatientAsync(async () =>
    {
        var found = await ApiClient.SearchPatientsAsync(search, CancellationToken.None);
        var known = found.Select(p => p.PatientId).ToHashSet();
        livePatients = [.. livePatients.Where(p => !known.Contains(p.PatientId)), .. found];
        patientStatus = found.Count == 0 ? "No patient has exactly this name or phone number." : $"{found.Count} patient(s) found.";
    });

    private Task LoadLiveAppointmentsAsync() => LoadPartAsync("Schedule", Can(ClinicPermissions.AppointmentsRead), async () =>
    {
        var day = clinicDate;
        liveAppointments = [];
        var rows = await ApiClient.ListAppointmentsAsync(day, CancellationToken.None);
        if (day == clinicDate) liveAppointments = rows;
    });

    private Task LoadLiveTreatmentsAsync() => LoadPartAsync("Treatments", Can(ClinicPermissions.CatalogueRead), async () =>
        liveTreatments = await ApiClient.ListTreatmentsAsync(Can(ClinicPermissions.CatalogueWrite), CancellationToken.None));

    private Task LoadLiveRecallsAsync() => LoadPartAsync("Recalls", Can(ClinicPermissions.AppointmentsRead), async () =>
        liveRecalls = await ApiClient.ListRecallsAsync(clinicDate.AddYears(1), CancellationToken.None));

    private Task LoadLiveActivityAsync() => LoadPartAsync("Activity", Can(ClinicPermissions.AccessActivityRead), async () =>
        liveActivity = await ApiClient.ListActivityAsync(CancellationToken.None));

    private async Task LoadLiveReportsAsync()
    {
        liveDailySummary = null;
        liveRangeReport = null;
        await LoadPartAsync("Daily totals", CanUseBilling, async () => liveDailySummary = await ApiClient.GetDailySummaryAsync(clinicDate, CancellationToken.None));
        await LoadPartAsync("Revenue report", Can(ClinicPermissions.BillingPaymentWrite), async () => liveRangeReport = await ApiClient.GetRangeReportAsync(reportFromDate, reportToDate, CancellationToken.None));
    }

    private async Task LoadSelectedPatientLiveDataAsync()
    {
        if (SelectedPatient is not { } patient) return;
        await LoadSelectedPatientClinicalAsync(patient.PatientId);
        await LoadSelectedPatientBillingAsync(patient.PatientId);
    }

    private Task LoadSelectedPatientClinicalAsync(Guid patientId) => LoadPartAsync("Medical records", Can(ClinicPermissions.ClinicalRead), async () =>
    {
        var history = await ApiClient.ListMedicalHistoryAsync(patientId, CancellationToken.None);
        if (!IsSelected(patientId)) return;
        liveHistory = history;
        liveHistoryLoaded = true;
        await LoadSelectedPatientChartAsync(patientId);
    });

    private async Task LoadSelectedPatientChartAsync(Guid patientId)
    {
        var chart = await ApiClient.ListDentalChartAsync(patientId, CancellationToken.None);
        var visits = await ApiClient.ListVisitsAsync(patientId, CancellationToken.None);
        var plans = await ApiClient.ListTreatmentPlansAsync(patientId, CancellationToken.None);
        var images = await ApiClient.ListImagesAsync(patientId, CancellationToken.None);
        if (IsSelected(patientId)) (liveChart, liveVisits, livePlans, liveImages) = (chart, visits, plans, images);
    }

    private Task LoadSelectedPatientBillingAsync(Guid patientId) => LoadPartAsync("Billing", CanUseBilling, async () =>
    {
        var invoices = await ApiClient.ListInvoicesAsync(patientId, CancellationToken.None);
        var receipts = await Task.WhenAll(invoices.Select(i => ApiClient.GetReceiptAsync(i.InvoiceId, CancellationToken.None)));
        if (!IsSelected(patientId)) return;
        liveInvoices = invoices;
        livePayments = receipts.SelectMany(r => r?.Payments ?? []).ToArray();
        liveAdjustments = receipts.SelectMany(r => r?.Adjustments ?? []).ToArray();
    });

    /// <summary>A slow answer for the previous patient must not replace the records of the patient now on screen.</summary>
    private bool IsSelected(Guid patientId) => SelectedPatient?.PatientId == patientId;

    private async Task LoadPartAsync(string part, bool allowed, Func<Task> load)
    {
        loadWarnings.Remove(part);
        if (!allowed) return;
        try { await load(); }
        catch (Exception ex) { loadWarnings[part] = DescribeFailure(ex); }
    }

    private static string DescribeFailure(Exception ex) => ex is not HttpRequestException http ? ex.Message : http.StatusCode switch
    {
        null => "The clinic server cannot be reached.",
        HttpStatusCode.Unauthorized => "Your session has ended. Sign in again.",
        HttpStatusCode.Forbidden => $"Your account is not allowed to do this. ({http.Message})",
        _ => http.Message
    };

    private void ClearSelectedPatientState()
    {
        ClearLivePatientRecords();
        patientStatus = patientError = null;
        clinicalStatus = clinicalError = null;
        billingStatus = billingError = null;
    }

    private void ClearLivePatientRecords()
    {
        liveHistoryLoaded = false;
        (liveHistory, liveChart, liveVisits, livePlans, liveImages) = ([], [], [], [], []);
        (liveInvoices, livePayments, liveAdjustments) = ([], [], []);
    }

    private void ClearLiveReferenceData()
    {
        loadWarnings.Clear();
        (liveDentists, liveTreatments, liveRecalls, liveVisitRequests, liveActivity) = ([], [], [], [], []);
        (liveDailySummary, liveRangeReport, liveExportManifest) = (null, null, null);
    }

    private static TreatmentSummaryDto ToSummary(TreatmentDetailDto t) =>
        new(t.TreatmentId, t.Code, t.Name, t.DefaultDurationMinutes, t.DefaultFeeNpr, t.IsActive);

    private static AdminSummaryPanel.AuditTrailEntry ToAuditEntry(ActivityAuditEntry e) =>
        new(e.OccurredUtc, e.ResourceType, e.Action, e.ActorAccountId?.ToString("N")[..8] ?? "System", $"Result: {e.Outcome}");

    private static AppointmentManagerPanel.PublicVisitRequestDraft ToDraft(PulledPublicRequestDto r) => new(
        r.ExternalRequestId, r.RequesterLabel, string.Empty, r.PreferredWindow, r.PreferredDate,
        SuggestedStart(r.PreferredWindow), 30, r.PreferredTreatmentCode, $"Preferred time: {r.PreferredWindow}");

    private static TimeOnly SuggestedStart(string window) =>
        window.Contains("afternoon", StringComparison.OrdinalIgnoreCase) ? new(14, 0) : new(10, 0);
}

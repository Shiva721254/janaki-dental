using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Clinic.UI.Services;

internal sealed record ApiAuthMeDto(
    Guid AccountId, string Username, string[] Roles, string[] Permissions, string? DeviceId);

internal sealed record ApiPatientDto(
    Guid PatientId, string ClinicNumber, string FullName, string? Phone,
    string? DateOfBirth, string? NotesNonClinical, bool IsActive, long RowVersion);

internal sealed record ApiTreatmentDto(
    Guid TreatmentId, string Code, string Name, int DefaultDurationMinutes,
    decimal DefaultFeeNpr, bool IsActive, long RowVersion);

internal sealed record ApiAppointmentDto(
    Guid AppointmentId, Guid PatientId, Guid DentistAccountId, Guid? TreatmentId,
    int ChairNumber, DateTimeOffset StartUtc, DateTimeOffset EndUtc, string Status, long RowVersion);

internal sealed record ApiOfflineCopyDto(
    Guid AccountId, string DeviceId, DateTimeOffset LastOnlineAuthUtc, DateTimeOffset UnlockExpiresUtc,
    object[] Patients, object[] Appointments, object[] Treatments, object[] ReceiptKeys);

internal sealed record ApiSyncWireEnvelope(
    [property: JsonPropertyName("operation_id")] Guid OperationId,
    [property: JsonPropertyName("author_account_id")] Guid AuthorAccountId,
    [property: JsonPropertyName("device_id")] string DeviceId,
    [property: JsonPropertyName("operation_type")] string OperationType,
    [property: JsonPropertyName("resource_id")] Guid ResourceId,
    [property: JsonPropertyName("expected_row_version")] string ExpectedRowVersion,
    [property: JsonPropertyName("payload")] object Payload);

public sealed class ApiClinicAuthUiService(IClinicApiClient api) : IClinicAuthUiService
{
    public async Task<ClinicSessionViewModel> GetCurrentSessionAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var resp = await api.GetAsync("/api/v1/auth/me", cancellationToken);
            if (!resp.IsSuccessStatusCode) return ClinicSessionViewModel.Unauthenticated;
            var dto = await resp.Content.ReadFromJsonAsync<ApiAuthMeDto>(cancellationToken);
            return dto is null
                ? ClinicSessionViewModel.Unauthenticated
                : new ClinicSessionViewModel(true, dto.AccountId, dto.Username, dto.Roles, dto.Permissions, dto.DeviceId);
        }
        catch (HttpRequestException) { return ClinicSessionViewModel.Unauthenticated; }
    }

    public async Task<UiActionFeedback> LoginAsync(LoginFormModel form, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(form.Username) || string.IsNullOrWhiteSpace(form.Password))
            return new UiActionFeedback(false, "Username and password are required.");
        var body = BuildLoginBody(form);
        using var resp = await api.SendWithCsrfAsync(HttpMethod.Post, "/api/v1/auth/login", body, cancellationToken);
        return MapLoginResponse(resp.StatusCode);
    }

    public async Task LogoutAsync(CancellationToken cancellationToken)
    {
        try { using var _ = await api.SendWithCsrfAsync(HttpMethod.Post, "/api/v1/auth/logout", null, cancellationToken); }
        catch (HttpRequestException) { /* Offline logout still locks local UI */ }
    }

    private static object BuildLoginBody(LoginFormModel f) => new
    {
        username = f.Username.Trim(),
        password = f.Password,
        totpCode = string.IsNullOrWhiteSpace(f.MfaCode) ? null : f.MfaCode.Trim(),
        deviceId = string.IsNullOrWhiteSpace(f.DeviceId) ? null : f.DeviceId.Trim(),
        deviceCredential = string.IsNullOrWhiteSpace(f.DeviceCredential) ? null : f.DeviceCredential.Trim()
    };

    private static UiActionFeedback MapLoginResponse(HttpStatusCode code) => code switch
    {
        HttpStatusCode.OK => new(true, "Authenticated online session established."),
        HttpStatusCode.Unauthorized => new(false, "Invalid credentials or MFA code (401)."),
        HttpStatusCode.Forbidden => new(false, "Account locked or device not authorized (403)."),
        HttpStatusCode.TooManyRequests => new(false, "Too many login attempts; wait before retrying (429)."),
        _ => new(false, "Online login failed; check server connectivity.")
    };
}

public sealed class ApiPatientUiService(IClinicApiClient api) : IPatientUiService
{
    public async Task<IReadOnlyList<PatientViewModel>> SearchAsync(string? query, CancellationToken cancellationToken)
    {
        var trimmed = (query ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed)) return [];
        using var resp = await api.GetAsync($"/api/v1/patients?search={Uri.EscapeDataString(trimmed)}", cancellationToken);
        if (!resp.IsSuccessStatusCode) return [];
        var rows = await resp.Content.ReadFromJsonAsync<ApiPatientDto[]>(cancellationToken) ?? [];
        return rows.Select(MapPatient).ToArray();
    }

    public async Task<UiActionFeedback> SaveAsync(PatientFormModel form, Guid? editingPatientId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(form.FullName) || string.IsNullOrWhiteSpace(form.ClinicNumber))
            return new UiActionFeedback(false, "Clinic number and full name are required.");
        using var resp = editingPatientId is null
            ? await api.SendWithCsrfAsync(HttpMethod.Post, "/api/v1/patients", BuildCreateBody(form), cancellationToken)
            : await api.SendWithCsrfAsync(HttpMethod.Put, $"/api/v1/patients/{editingPatientId:D}", BuildUpdateBody(form), cancellationToken);
        return MapWriteResponse(resp.StatusCode, editingPatientId is null ? "Registered patient." : "Updated patient demographics.");
    }

    public async Task<UiActionFeedback> DeactivateAsync(Guid patientId, long expectedRowVersion, CancellationToken cancellationToken)
    {
        var body = new { expectedRowVersion };
        using var resp = await api.SendWithCsrfAsync(HttpMethod.Post, $"/api/v1/patients/{patientId:D}/deactivate", body, cancellationToken);
        return MapWriteResponse(resp.StatusCode, "Deactivated patient record.");
    }

    private static object BuildDemographics(PatientFormModel f) => new
    {
        fullName = f.FullName.Trim(),
        phone = NullIfBlank(f.Phone),
        dateOfBirth = NullIfBlank(f.DateOfBirth),
        notesNonClinical = NullIfBlank(f.NonClinicalNotes)
    };

    private static object BuildCreateBody(PatientFormModel f) => new
    {
        patientId = Guid.NewGuid(),
        clinicNumber = f.ClinicNumber.Trim(),
        demographics = BuildDemographics(f),
        confirmDuplicate = f.ConfirmDuplicate
    };

    private static object BuildUpdateBody(PatientFormModel f) => new
    {
        expectedRowVersion = f.ExpectedRowVersion,
        demographics = BuildDemographics(f),
        confirmDuplicate = f.ConfirmDuplicate
    };

    private static PatientViewModel MapPatient(ApiPatientDto d) =>
        new(d.PatientId, d.ClinicNumber, d.FullName, d.Phone, d.DateOfBirth, d.NotesNonClinical, d.IsActive, d.RowVersion);

    private static UiActionFeedback MapWriteResponse(HttpStatusCode code, string okMsg) => code switch
    {
        HttpStatusCode.OK or HttpStatusCode.Created => new(true, okMsg),
        HttpStatusCode.Conflict => new(false, "Duplicate patient or concurrent modification conflict (409).", IsConflict: true),
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new(false, "Authentication or permission required."),
        _ => new(false, "Patient save rejected; verify inputs and retry.")
    };

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class ApiCatalogueUiService(IClinicApiClient api) : ICatalogueUiService
{
    public async Task<IReadOnlyList<TreatmentViewModel>> ListAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        var flag = includeInactive ? "true" : "false";
        using var resp = await api.GetAsync($"/api/v1/catalogue/treatments?includeInactive={flag}", cancellationToken);
        if (!resp.IsSuccessStatusCode) return [];
        var rows = await resp.Content.ReadFromJsonAsync<ApiTreatmentDto[]>(cancellationToken) ?? [];
        return rows.Select(MapTreatment).ToArray();
    }

    public async Task<UiActionFeedback> SaveAsync(TreatmentFormModel form, Guid? editingTreatmentId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(form.Code) || string.IsNullOrWhiteSpace(form.Name))
            return new UiActionFeedback(false, "Treatment code and name are required.");
        using var resp = editingTreatmentId is null
            ? await api.SendWithCsrfAsync(HttpMethod.Post, "/api/v1/catalogue/treatments", BuildCreateBody(form), cancellationToken)
            : await api.SendWithCsrfAsync(HttpMethod.Put, $"/api/v1/catalogue/treatments/{editingTreatmentId:D}", BuildUpdateBody(form), cancellationToken);
        return MapCatalogueStatus(resp.StatusCode, editingTreatmentId is null ? "Created treatment." : "Updated treatment.");
    }

    public async Task<UiActionFeedback> SetActiveAsync(Guid treatmentId, bool active, long expectedRowVersion, CancellationToken cancellationToken)
    {
        var action = active ? "reactivate" : "deactivate";
        var path = $"/api/v1/catalogue/treatments/{treatmentId:D}/{action}";
        using var resp = await api.SendWithCsrfAsync(HttpMethod.Post, path, new { expectedRowVersion }, cancellationToken);
        return MapCatalogueStatus(resp.StatusCode, active ? "Reactivated treatment." : "Deactivated treatment.");
    }

    private static object BuildCreateBody(TreatmentFormModel f) => new
    {
        code = f.Code.Trim(),
        name = f.Name.Trim(),
        defaultDurationMinutes = f.DefaultDurationMinutes,
        defaultFeeNpr = f.DefaultFeeNpr
    };

    private static object BuildUpdateBody(TreatmentFormModel f) => new
    {
        name = f.Name.Trim(),
        defaultDurationMinutes = f.DefaultDurationMinutes,
        defaultFeeNpr = f.DefaultFeeNpr,
        expectedRowVersion = f.ExpectedRowVersion
    };

    private static TreatmentViewModel MapTreatment(ApiTreatmentDto d) =>
        new(d.TreatmentId, d.Code, d.Name, d.DefaultDurationMinutes, d.DefaultFeeNpr,
            string.Format(CultureInfo.InvariantCulture, "NPR {0:N2}", d.DefaultFeeNpr), d.IsActive, d.RowVersion);

    private static UiActionFeedback MapCatalogueStatus(HttpStatusCode code, string okMsg) => code switch
    {
        HttpStatusCode.OK or HttpStatusCode.Created => new(true, okMsg),
        HttpStatusCode.Conflict => new(false, "Duplicate treatment code or version conflict (409).", IsConflict: true),
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new(false, "Catalogue write permission required."),
        _ => new(false, "Catalogue update rejected; verify code, duration and NPR fee.")
    };
}

public sealed class ApiAppointmentUiService(IClinicApiClient api) : IAppointmentUiService
{
    private static readonly TimeSpan KathmanduOffset = TimeSpan.FromMinutes(345);

    public async Task<IReadOnlyList<AppointmentViewModel>> ListScheduleAsync(string viewMode, CancellationToken cancellationToken)
    {
        var startDate = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(KathmanduOffset).DateTime);
        var days = string.Equals(viewMode, "weekly", StringComparison.OrdinalIgnoreCase) ? 7 : 1;
        var results = new List<AppointmentViewModel>();
        for (var i = 0; i < days; i++) results.AddRange(await FetchDayAsync(startDate.AddDays(i), cancellationToken));
        return results;
    }

    public async Task<UiActionFeedback> SubmitBookingAsync(AppointmentBookingInput input, CancellationToken cancellationToken)
    {
        if (!TryBuildSlot(input, out var slot, out var error)) return new UiActionFeedback(false, error);
        var body = new { appointmentId = Guid.NewGuid(), patientId = input.PatientId, slot };
        using var resp = await api.SendWithCsrfAsync(HttpMethod.Post, "/api/v1/appointments", body, cancellationToken);
        return MapBookingStatus(resp.StatusCode, input.ChairNumber, input.StartTimeLabel);
    }

    public async Task<UiActionFeedback> RescheduleAsync(
        Guid appointmentId, long expectedRowVersion, AppointmentBookingInput input, CancellationToken cancellationToken)
    {
        if (!TryBuildSlot(input, out var slot, out var error)) return new UiActionFeedback(false, error);
        var body = new { expectedRowVersion, slot };
        using var resp = await api.SendWithCsrfAsync(HttpMethod.Put, $"/api/v1/appointments/{appointmentId:D}", body, cancellationToken);
        return MapBookingStatus(resp.StatusCode, input.ChairNumber, input.StartTimeLabel);
    }

    public async Task<UiActionFeedback> ChangeStatusAsync(
        Guid appointmentId, long expectedRowVersion, string status, CancellationToken cancellationToken)
    {
        var body = new { expectedRowVersion, status };
        using var resp = await api.SendWithCsrfAsync(HttpMethod.Post, $"/api/v1/appointments/{appointmentId:D}/status", body, cancellationToken);
        return MapStatusChange(resp.StatusCode, status);
    }

    private async Task<IReadOnlyList<AppointmentViewModel>> FetchDayAsync(DateOnly date, CancellationToken ct)
    {
        using var resp = await api.GetAsync($"/api/v1/appointments?clinicDate={date:yyyy-MM-dd}", ct);
        if (!resp.IsSuccessStatusCode) return [];
        var rows = await resp.Content.ReadFromJsonAsync<ApiAppointmentDto[]>(ct) ?? [];
        return rows.Select(MapAppointment).ToArray();
    }

    private static bool TryBuildSlot(AppointmentBookingInput input, out object slot, out string error)
    {
        slot = new { };
        if (input.PatientId == Guid.Empty || input.DentistAccountId == Guid.Empty)
            return FailSlot("Patient and dentist selection are required.", out error);
        if (!TryParseKathmanduRange(input, out var startUtc, out var endUtc))
            return FailSlot("Use YYYY-MM-DD date and HH:mm start/end times with end after start.", out error);
        slot = new { dentistAccountId = input.DentistAccountId, treatmentId = input.TreatmentId, chairNumber = input.ChairNumber, startUtc, endUtc };
        error = string.Empty;
        return true;
    }

    private static bool TryParseKathmanduRange(AppointmentBookingInput i, out DateTimeOffset startUtc, out DateTimeOffset endUtc)
    {
        startUtc = default;
        endUtc = default;
        if (!DateOnly.TryParseExact(i.ClinicDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return false;
        if (!TimeOnly.TryParseExact(i.StartTimeLabel, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var s)) return false;
        if (!TimeOnly.TryParseExact(i.EndTimeLabel, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var e)) return false;
        startUtc = new DateTimeOffset(date.ToDateTime(s), KathmanduOffset).ToUniversalTime();
        endUtc = new DateTimeOffset(date.ToDateTime(e), KathmanduOffset).ToUniversalTime();
        return endUtc > startUtc;
    }

    private static bool FailSlot(string message, out string error)
    {
        error = message;
        return false;
    }

    private static AppointmentViewModel MapAppointment(ApiAppointmentDto a)
    {
        var s = a.StartUtc.ToOffset(KathmanduOffset);
        var e = a.EndUtc.ToOffset(KathmanduOffset);
        return new(a.AppointmentId, a.PatientId, a.DentistAccountId, a.TreatmentId, a.PatientId.ToString("D")[..8], "Scheduled", a.ChairNumber,
            s.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), s.ToString("HH:mm", CultureInfo.InvariantCulture),
            e.ToString("HH:mm", CultureInfo.InvariantCulture), a.Status, HasConflict: false, ConflictReason: null, a.RowVersion);
    }

    private static UiActionFeedback MapBookingStatus(HttpStatusCode code, int chair, string start) => code switch
    {
        HttpStatusCode.OK or HttpStatusCode.Created => new(true, $"Saved Chair {chair} at {start}."),
        HttpStatusCode.Conflict => new(false, $"Visible chair conflict (409): Chair {chair} overlaps at {start}.", IsConflict: true),
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new(false, "Authentication or appointment write permission required."),
        _ => new(false, "Appointment request rejected; verify dentist, patient and slot.")
    };

    private static UiActionFeedback MapStatusChange(HttpStatusCode code, string status) => code switch
    {
        HttpStatusCode.OK => new(true, $"Appointment marked {status}."),
        HttpStatusCode.Conflict => new(false, "Concurrent appointment modification conflict (409).", IsConflict: true),
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new(false, "Appointment write permission required."),
        _ => new(false, "Status transition rejected.")
    };
}

public sealed class ApiOfflineSyncUiService(IClinicApiClient api) : IOfflineSyncUiService
{
    private bool _isLocked = true;
    private readonly List<PendingSyncItemViewModel> _items = [];

    public async Task<OfflineBannerState> GetBannerStateAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var resp = await api.GetAsync("/api/v1/auth/me", cancellationToken);
            if (!resp.IsSuccessStatusCode) return SetLockedState(true, "Online Reauthentication Required (401/403)");
            _isLocked = false;
            return BuildState(isOnline: true, "Authenticated Online Session");
        }
        catch (HttpRequestException) { return BuildState(isOnline: false, "Offline Mode — Pending Operations Sealed Locally"); }
    }

    public Task<IReadOnlyList<PendingSyncItemViewModel>> ListPendingAndConflictsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PendingSyncItemViewModel>>(_items.ToArray());

    public async Task<OfflineBannerState> RequestLockAsync(CancellationToken cancellationToken)
    {
        _isLocked = true;
        try { using var _ = await api.SendWithCsrfAsync(HttpMethod.Post, "/api/v1/auth/logout", null, cancellationToken); }
        catch (HttpRequestException) { /* Offline lock still enforced locally */ }
        return BuildState(isOnline: false, "Session Locked — Reauthentication Required");
    }

    public async Task<OfflineBannerState> RequestReauthenticateAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var resp = await api.GetAsync("/api/v1/auth/me", cancellationToken);
            _isLocked = !resp.IsSuccessStatusCode;
            return BuildState(resp.IsSuccessStatusCode, _isLocked ? "Server Login & MFA Required to Unlock" : "Authenticated Online Session");
        }
        catch (HttpRequestException) { return BuildState(isOnline: false, "Offline — Server Reauthentication Required"); }
    }

    public async Task<OfflineCopySummary?> HydrateOfflineCopyAsync(CancellationToken cancellationToken)
    {
        using var resp = await api.GetAsync("/api/v1/offline-copy", cancellationToken);
        if (!resp.IsSuccessStatusCode) return null;
        var dto = await resp.Content.ReadFromJsonAsync<ApiOfflineCopyDto>(cancellationToken);
        return dto is null
            ? null
            : new OfflineCopySummary(dto.AccountId, dto.DeviceId, dto.LastOnlineAuthUtc, dto.UnlockExpiresUtc,
                dto.Patients.Length, dto.Appointments.Length, dto.Treatments.Length, dto.ReceiptKeys.Length);
    }

    public async Task<UiActionFeedback> SubmitSyncOperationAsync(SyncOperationEnvelopeInput input, CancellationToken cancellationToken)
    {
        var wire = new ApiSyncWireEnvelope(
            input.OperationId, input.AuthorAccountId, input.DeviceId, input.OperationType,
            input.ResourceId, input.ExpectedRowVersion.ToString(CultureInfo.InvariantCulture), input.Payload);
        using var resp = await api.SendWithCsrfAsync(HttpMethod.Post, "/api/v1/sync/operations", wire, cancellationToken);
        if (resp.StatusCode == HttpStatusCode.Conflict) RecordConflict(input);
        return MapSyncResponse(resp.StatusCode);
    }

    public Task<UiActionFeedback> MarkConflictReviewedAsync(Guid operationId, CancellationToken cancellationToken)
    {
        var removed = _items.RemoveAll(i => i.OperationId == operationId && i.State == "conflict");
        return Task.FromResult(removed > 0
            ? new UiActionFeedback(true, "Conflict marked reviewed.")
            : new UiActionFeedback(false, "Conflict item not found."));
    }

    private void RecordConflict(SyncOperationEnvelopeInput input) =>
        _items.Add(new(input.OperationId, input.OperationType, $"{input.OperationType} ({input.ResourceId:D})", "conflict", "Server rejected operation with 409 Conflict.", null));

    private static UiActionFeedback MapSyncResponse(HttpStatusCode code) => code switch
    {
        HttpStatusCode.OK => new(true, "Sync operation accepted and receipt issued."),
        HttpStatusCode.Conflict => new(false, "Sync operation conflict recorded (409).", IsConflict: true),
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new(false, "Online reauthentication required for sync."),
        _ => new(false, "Sync operation rejected.")
    };

    private OfflineBannerState SetLockedState(bool isOnline, string message)
    {
        _isLocked = true;
        return BuildState(isOnline, message);
    }

    private OfflineBannerState BuildState(bool isOnline, string message) =>
        new(isOnline, _isLocked, OfflineWindowExpired: false, NewOfflineWritesBlocked: false,
            _items.Count(i => i.State == "pending"), _items.Count(i => i.State == "conflict"), message);
}

public static class ClinicApiUiServiceExtensions
{
    public static IServiceCollection AddClinicUiApiServices(this IServiceCollection services)
    {
        services.AddScoped<IClinicApiClient, HttpClinicApiClient>();
        services.AddScoped<IClinicAuthUiService, ApiClinicAuthUiService>();
        services.AddScoped<IPatientUiService, ApiPatientUiService>();
        services.AddScoped<ICatalogueUiService, ApiCatalogueUiService>();
        services.AddScoped<IAppointmentUiService, ApiAppointmentUiService>();
        services.AddScoped<IOfflineSyncUiService, ApiOfflineSyncUiService>();
        return services;
    }
}

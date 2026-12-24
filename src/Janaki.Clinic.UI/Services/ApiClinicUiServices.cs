using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Clinic.UI.Services;

internal sealed record ApiPatientDto(
    Guid PatientId, string ClinicNumber, string FullName, string? Phone,
    string? DateOfBirth, string? NotesNonClinical, bool IsActive, long RowVersion);

internal sealed record ApiTreatmentDto(
    Guid TreatmentId, string Code, string Name, int DefaultDurationMinutes,
    decimal DefaultFeeNpr, bool IsActive, long RowVersion);

internal sealed record ApiAppointmentDto(
    Guid AppointmentId, Guid PatientId, int ChairNumber,
    DateTimeOffset StartUtc, DateTimeOffset EndUtc, string Status, long RowVersion);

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

    private static object BuildCreateBody(PatientFormModel f) => new
    {
        clinicNumber = f.ClinicNumber.Trim(),
        fullName = f.FullName.Trim(),
        phone = NullIfBlank(f.Phone),
        dateOfBirth = NullIfBlank(f.DateOfBirth),
        notesNonClinical = NullIfBlank(f.NonClinicalNotes),
        confirmDuplicate = f.ConfirmDuplicate
    };

    private static object BuildUpdateBody(PatientFormModel f) => new
    {
        fullName = f.FullName.Trim(),
        phone = NullIfBlank(f.Phone),
        dateOfBirth = NullIfBlank(f.DateOfBirth),
        notesNonClinical = NullIfBlank(f.NonClinicalNotes),
        expectedRowVersion = f.ExpectedRowVersion,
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

    private static TreatmentViewModel MapTreatment(ApiTreatmentDto d) =>
        new(d.TreatmentId, d.Code, d.Name, d.DefaultDurationMinutes,
            string.Format(CultureInfo.InvariantCulture, "NPR {0:N2}", d.DefaultFeeNpr), d.IsActive, d.RowVersion);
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

    public async Task<UiActionFeedback> SubmitBookingAsync(
        Guid patientId, string treatmentName, int chairNumber, string startTimeLabel, CancellationToken cancellationToken)
    {
        if (!TimeOnly.TryParseExact(startTimeLabel, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime))
            return new UiActionFeedback(false, "Start time must use HH:mm format.");
        var startUtc = BuildKathmanduStartUtc(startTime);
        var body = new { patientId, dentistAccountId = Guid.Empty, treatmentId = (Guid?)null, chairNumber, startUtc, endUtc = startUtc.AddMinutes(30) };
        using var resp = await api.SendWithCsrfAsync(HttpMethod.Post, "/api/v1/appointments", body, cancellationToken);
        return MapBookingStatus(resp.StatusCode, chairNumber, startTimeLabel);
    }

    private async Task<IReadOnlyList<AppointmentViewModel>> FetchDayAsync(DateOnly date, CancellationToken ct)
    {
        using var resp = await api.GetAsync($"/api/v1/appointments?clinicDate={date:yyyy-MM-dd}", ct);
        if (!resp.IsSuccessStatusCode) return [];
        var rows = await resp.Content.ReadFromJsonAsync<ApiAppointmentDto[]>(ct) ?? [];
        return rows.Select(MapAppointment).ToArray();
    }

    private static DateTimeOffset BuildKathmanduStartUtc(TimeOnly time)
    {
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(KathmanduOffset).DateTime);
        return new DateTimeOffset(today.ToDateTime(time), KathmanduOffset).ToUniversalTime();
    }

    private static AppointmentViewModel MapAppointment(ApiAppointmentDto a)
    {
        var s = a.StartUtc.ToOffset(KathmanduOffset);
        var e = a.EndUtc.ToOffset(KathmanduOffset);
        return new(a.AppointmentId, a.PatientId, a.PatientId.ToString("D")[..8], "Scheduled", a.ChairNumber,
            s.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), s.ToString("HH:mm", CultureInfo.InvariantCulture),
            e.ToString("HH:mm", CultureInfo.InvariantCulture), a.Status, HasConflict: false, ConflictReason: null, a.RowVersion);
    }

    private static UiActionFeedback MapBookingStatus(HttpStatusCode code, int chair, string start) => code switch
    {
        HttpStatusCode.OK or HttpStatusCode.Created => new(true, $"Booked Chair {chair} at {start}."),
        HttpStatusCode.Conflict => new(false, $"Visible chair conflict (409): Chair {chair} overlaps at {start}.", IsConflict: true),
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new(false, "Authentication or appointment write permission required."),
        _ => new(false, "Appointment request rejected; verify dentist, patient and slot.")
    };
}

public sealed class ApiOfflineSyncUiService(IClinicApiClient api) : IOfflineSyncUiService
{
    private bool _isLocked;
    private readonly List<PendingSyncItemViewModel> _conflicts = [];

    public async Task<OfflineBannerState> GetBannerStateAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var resp = await api.GetAsync("/api/v1/auth/me", cancellationToken);
            if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return SetLockedState("Online Reauthentication Required (401/403)");
            return BuildState(isOnline: resp.IsSuccessStatusCode, resp.IsSuccessStatusCode ? "Authenticated Online Session" : "Server Unavailable — Offline Mode");
        }
        catch (HttpRequestException) { return BuildState(isOnline: false, "Offline Mode — Pending Operations Sealed Locally"); }
    }

    public Task<IReadOnlyList<PendingSyncItemViewModel>> ListPendingAndConflictsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PendingSyncItemViewModel>>(_conflicts.ToArray());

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

    public Task<UiActionFeedback> MarkConflictReviewedAsync(Guid operationId, CancellationToken cancellationToken)
    {
        var removed = _conflicts.RemoveAll(i => i.OperationId == operationId && i.State == "conflict");
        return Task.FromResult(removed > 0
            ? new UiActionFeedback(true, "Conflict marked reviewed.")
            : new UiActionFeedback(false, "Conflict item not found."));
    }

    private OfflineBannerState SetLockedState(string message)
    {
        _isLocked = true;
        return BuildState(isOnline: true, message);
    }

    private OfflineBannerState BuildState(bool isOnline, string message) =>
        new(isOnline, _isLocked, OfflineWindowExpired: false, NewOfflineWritesBlocked: false,
            _conflicts.Count(i => i.State == "pending"), _conflicts.Count(i => i.State == "conflict"), message);
}

public static class ClinicApiUiServiceExtensions
{
    public static IServiceCollection AddClinicUiApiServices(this IServiceCollection services)
    {
        services.AddScoped<IClinicApiClient, HttpClinicApiClient>();
        services.AddScoped<IPatientUiService, ApiPatientUiService>();
        services.AddScoped<ICatalogueUiService, ApiCatalogueUiService>();
        services.AddScoped<IAppointmentUiService, ApiAppointmentUiService>();
        services.AddScoped<IOfflineSyncUiService, ApiOfflineSyncUiService>();
        return services;
    }
}

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Clinic.UI.Services;

internal sealed record ApiAuthMeDto(
    Guid AccountId, string Username, string? DisplayName, JsonElement[]? Roles, string[]? Permissions);

internal sealed record ApiPatientDto(
    Guid PatientId, string ClinicNumber, string FullName, string? Phone,
    string? DateOfBirth, string? NotesNonClinical, bool IsActive, long RowVersion);

internal sealed record ApiTreatmentDto(
    Guid TreatmentId, string Code, string Name, int DefaultDurationMinutes,
    decimal DefaultFeeNpr, bool IsActive, long RowVersion);

internal sealed record ApiAppointmentDto(
    Guid AppointmentId, Guid PatientId, Guid DentistAccountId, Guid? TreatmentId,
    int ChairNumber, DateTimeOffset StartUtc, DateTimeOffset EndUtc, string Status, long RowVersion);

internal sealed record ApiReceiptKeyDto(
    [property: JsonPropertyName("key_id")] string KeyId,
    [property: JsonPropertyName("public_jwk")] SyncReceiptPublicJwkViewModel PublicJwk,
    [property: JsonPropertyName("not_before_utc")] DateTimeOffset NotBeforeUtc,
    [property: JsonPropertyName("expires_utc")] DateTimeOffset ExpiresUtc);

internal sealed record ApiOfflineCopyDto(
    [property: JsonPropertyName("account_id")] Guid AccountId,
    [property: JsonPropertyName("device_id")] string DeviceId,
    [property: JsonPropertyName("roles")] JsonElement[]? Roles,
    [property: JsonPropertyName("last_online_auth_utc")] DateTimeOffset LastOnlineAuthUtc,
    [property: JsonPropertyName("unlock_expires_utc")] DateTimeOffset UnlockExpiresUtc,
    [property: JsonPropertyName("cached_utc")] DateTimeOffset CachedUtc,
    [property: JsonPropertyName("schedule_start")] string? ScheduleStart,
    [property: JsonPropertyName("schedule_end_exclusive")] string? ScheduleEndExclusive,
    [property: JsonPropertyName("patients")] object[]? Patients,
    [property: JsonPropertyName("appointments")] object[]? Appointments,
    [property: JsonPropertyName("treatments")] object[]? Treatments,
    [property: JsonPropertyName("receipt_keys")] ApiReceiptKeyDto[]? ReceiptKeys);

internal sealed record ApiSyncWireEnvelope(
    [property: JsonPropertyName("operation_id")] Guid OperationId,
    [property: JsonPropertyName("author_account_id")] Guid AuthorAccountId,
    [property: JsonPropertyName("device_id")] string DeviceId,
    [property: JsonPropertyName("operation_type")] string OperationType,
    [property: JsonPropertyName("resource_id")] Guid ResourceId,
    [property: JsonPropertyName("expected_row_version")] string ExpectedRowVersion,
    [property: JsonPropertyName("payload")] object Payload);

internal sealed record ApiSignedReceiptPayload(
    [property: JsonPropertyName("actor_account_id")] Guid ActorAccountId,
    [property: JsonPropertyName("device_id")] string DeviceId,
    [property: JsonPropertyName("key_id")] string KeyId,
    [property: JsonPropertyName("occurred_utc")] DateTimeOffset OccurredUtc,
    [property: JsonPropertyName("operation_id")] Guid OperationId,
    [property: JsonPropertyName("outcome")] string Outcome,
    [property: JsonPropertyName("server_row_version")] string? ServerRowVersion,
    [property: JsonPropertyName("sync_receipt_id")] Guid SyncReceiptId);

public sealed class NativeEs256SyncReceiptVerifier : ISyncReceiptVerifier
{
    private static readonly TimeSpan MaxFutureSkew = TimeSpan.FromMinutes(5);

    public Task<ReceiptVerificationResult> VerifyAsync(
        SignedReceiptEnvelopeViewModel envelope,
        IReadOnlyList<SyncReceiptKeyViewModel> keys,
        SyncOperationEnvelopeInput expectedOperation,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(VerifyCore(envelope, keys, expectedOperation, nowUtc));
    }

    private static ReceiptVerificationResult VerifyCore(
        SignedReceiptEnvelopeViewModel env, IReadOnlyList<SyncReceiptKeyViewModel> keys, SyncOperationEnvelopeInput op, DateTimeOffset nowUtc)
    {
        if (!TryDecodeStrictBase64Url(env.Payload, out var payloadBytes) || payloadBytes.Length == 0) return Fail("invalid_payload_encoding");
        if (!TryDecodeStrictBase64Url(env.Signature, out var sigBytes) || sigBytes.Length != 64) return Fail("invalid_signature_encoding");
        if (!TryParsePayload(payloadBytes, out var data)) return Fail("invalid_receipt_json");
        var key = SelectUniqueKey(keys, data.KeyId);
        if (key is null) return Fail("unknown_or_ambiguous_key");
        if (!VerifySignature(key.PublicJwk, payloadBytes, sigBytes)) return Fail("invalid_signature");
        var err = ValidateClaims(data, key, op, nowUtc);
        return err is null ? new(true, data.Outcome, data.ServerRowVersion, data.SyncReceiptId, null) : Fail(err);
    }

    private static bool TryParsePayload(byte[] payloadBytes, out ApiSignedReceiptPayload data)
    {
        data = default!;
        try
        {
            var parsed = JsonSerializer.Deserialize<ApiSignedReceiptPayload>(payloadBytes);
            if (parsed is null) return false;
            data = parsed;
            return true;
        }
        catch (JsonException) { return false; }
    }

    private static SyncReceiptKeyViewModel? SelectUniqueKey(IReadOnlyList<SyncReceiptKeyViewModel> keys, string keyId)
    {
        var matches = keys.Where(k => string.Equals(k.KeyId, keyId, StringComparison.Ordinal)).ToArray();
        return matches.Length == 1 && matches[0].PublicJwk.D is null ? matches[0] : null;
    }

    private static bool VerifySignature(SyncReceiptPublicJwkViewModel jwk, byte[] payloadBytes, byte[] sigBytes)
    {
        if (jwk.Kty != "EC" || jwk.Crv != "P-256") return false;
        if (!TryDecodeStrictBase64Url(jwk.X, out var x) || !TryDecodeStrictBase64Url(jwk.Y, out var y) || x.Length != 32 || y.Length != 32) return false;
        try
        {
            using var ecdsa = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = x, Y = y } });
            return ecdsa.VerifyData(payloadBytes, sigBytes, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (CryptographicException) { return false; }
    }

    private static string? ValidateClaims(ApiSignedReceiptPayload d, SyncReceiptKeyViewModel k, SyncOperationEnvelopeInput op, DateTimeOffset nowUtc)
    {
        if (d.Outcome is not ("accepted" or "conflict")) return "invalid_receipt_outcome";
        if (d.OccurredUtc > nowUtc + MaxFutureSkew) return "future_receipt_timestamp";
        if (d.OccurredUtc < k.NotBeforeUtc || nowUtc < k.NotBeforeUtc) return "key_not_yet_valid";
        if (d.OccurredUtc >= k.ExpiresUtc || nowUtc >= k.ExpiresUtc) return "key_expired";
        if (d.OperationId != op.OperationId || d.ActorAccountId != op.AuthorAccountId || !string.Equals(d.DeviceId, op.DeviceId, StringComparison.Ordinal))
            return "identity_binding_mismatch";
        return ValidateRowVersion(d.Outcome, d.ServerRowVersion);
    }

    private static string? ValidateRowVersion(string outcome, string? raw)
    {
        if (outcome == "conflict" && raw is null) return null;
        return !string.IsNullOrEmpty(raw) && long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var v) && v > 0
            ? null
            : "invalid_row_version";
    }

    private static bool TryDecodeStrictBase64Url(string? value, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrEmpty(value) || value.Length % 4 == 1 || value.Contains('=', StringComparison.Ordinal)) return false;
        var padded = value.Replace('-', '+').Replace('_', '/') + new string('=', (4 - (value.Length % 4)) % 4);
        try
        {
            bytes = Convert.FromBase64String(padded);
            var canonical = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return string.Equals(canonical, value, StringComparison.Ordinal);
        }
        catch (FormatException) { return false; }
    }

    private static ReceiptVerificationResult Fail(string reason) => new(false, null, null, null, reason);
}

public sealed class ApiClinicAuthUiService(IClinicApiClient api) : IClinicAuthUiService
{
    public async Task<ClinicSessionViewModel> GetCurrentSessionAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var resp = await api.GetAsync("/api/v1/auth/me", cancellationToken);
            if (!resp.IsSuccessStatusCode) return ClinicSessionViewModel.Unauthenticated;
            var dto = await resp.Content.ReadFromJsonAsync<ApiAuthMeDto>(cancellationToken);
            return MapAuthenticatedSession(dto);
        }
        catch (HttpRequestException) { return ClinicSessionViewModel.Unauthenticated; }
        catch (JsonException) { return ClinicSessionViewModel.Unauthenticated; }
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

    private static ClinicSessionViewModel MapAuthenticatedSession(ApiAuthMeDto? dto)
    {
        if (dto is null || dto.AccountId == Guid.Empty || string.IsNullOrWhiteSpace(dto.Username))
            return ClinicSessionViewModel.Unauthenticated;
        if (!TryParseRoles(dto.Roles, out var roles)) return ClinicSessionViewModel.Unauthenticated;
        var permissions = dto.Permissions ?? [];
        return new ClinicSessionViewModel(true, dto.AccountId, dto.Username, roles, permissions, DeviceId: null);
    }

    private static bool TryParseRoles(JsonElement[]? rawRoles, out IReadOnlyList<string> parsed)
    {
        parsed = [];
        if (rawRoles is null || rawRoles.Length == 0) return false;
        var list = new List<string>(rawRoles.Length);
        foreach (var el in rawRoles)
        {
            var name = ParseSingleRole(el);
            if (name is null) return false;
            list.Add(name);
        }
        parsed = list;
        return true;
    }

    private static string? ParseSingleRole(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.Number when el.TryGetInt32(out var code) => MapRoleCode(code),
        JsonValueKind.String => MapRoleName(el.GetString()),
        _ => null
    };

    private static string? MapRoleCode(int code) => code switch
    {
        1 => "Receptionist",
        2 => "Dentist",
        3 => "DentalAssistant",
        4 => "Administrator",
        5 => "Owner",
        _ => null
    };

    private static string? MapRoleName(string? name) => name switch
    {
        "Receptionist" or "Dentist" or "DentalAssistant" or "Administrator" or "Owner" => name,
        _ => null
    };

    private static object BuildLoginBody(LoginFormModel f) => new
    {
        username = f.Username.Trim(),
        password = f.Password,
        mfaCode = string.IsNullOrWhiteSpace(f.MfaCode) ? null : f.MfaCode.Trim(),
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

public sealed class ApiOfflineSyncUiService(
    IClinicApiClient api,
    ISyncReceiptVerifier? receiptVerifier = null,
    Func<DateTimeOffset>? utcNowProvider = null,
    IClinicUiOfflineLock? browserLock = null,
    IClinicOfflineWorkspaceStore? durableStore = null) : IOfflineSyncUiService
{
    private readonly ISyncReceiptVerifier _verifier = receiptVerifier ?? new NativeEs256SyncReceiptVerifier();
    private readonly Func<DateTimeOffset> _utcNow = utcNowProvider ?? (() => DateTimeOffset.UtcNow);
    private bool _isLocked = true;
    private readonly List<PendingSyncItemViewModel> _items = [];
    private SyncReceiptKeyViewModel[] _cachedKeys = [];
    private ApiOfflineCopyDto? _lastOfflineCopy;

    [ActivatorUtilitiesConstructor]
    public ApiOfflineSyncUiService(IClinicApiClient api) : this(api, null, null, null, null)
    {
    }

    public async Task<OfflineBannerState> GetBannerStateAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var resp = await api.GetAsync("/api/v1/auth/me", cancellationToken);
            if (!resp.IsSuccessStatusCode) return await BuildLockedUnauthorizedBannerAsync(cancellationToken);
            _isLocked = false;
            return await BuildDurableBannerAsync(true, false, "Authenticated Online Session", cancellationToken);
        }
        catch (HttpRequestException) { return await BuildDurableBannerAsync(false, _isLocked, "Offline Mode - Pending Operations Sealed Locally", cancellationToken); }
    }

    private async Task<OfflineBannerState> BuildLockedUnauthorizedBannerAsync(CancellationToken ct)
    {
        await ClearLocalIdentityStateAsync(ct);
        return await BuildDurableBannerAsync(true, true, "Online Reauthentication Required (401/403)", ct);
    }

    public async Task<IReadOnlyList<PendingSyncItemViewModel>> ListPendingAndConflictsAsync(CancellationToken cancellationToken)
    {
        if (durableStore is null) return _items.ToArray();
        var entries = await durableStore.ListDurableOperationsAsync(cancellationToken);
        return entries.Select(MapDurableEntry).ToArray();
    }

    public async Task<OfflineBannerState> RequestLockAsync(CancellationToken cancellationToken)
    {
        _isLocked = true;
        ClearCachedIdentity();
        var crossTabLocked = durableStore is not null
            ? await durableStore.LockWorkspaceAsync(cancellationToken)
            : (browserLock is null || await browserLock.BroadcastCrossTabLockAsync(cancellationToken));
        try { using var _ = await api.SendWithCsrfAsync(HttpMethod.Post, "/api/v1/auth/logout", null, cancellationToken); }
        catch (HttpRequestException) { /* Offline lock still enforced locally */ }
        return await BuildDurableBannerAsync(false, true, crossTabLocked ? "Session Locked - Reauthentication Required" : "Local Session Locked - Cross-Tab Lock Unavailable", cancellationToken);
    }

    public async Task<OfflineBannerState> RequestReauthenticateAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var resp = await api.GetAsync("/api/v1/auth/me", cancellationToken);
            _isLocked = !resp.IsSuccessStatusCode;
            if (_isLocked) ClearCachedIdentity();
            return await BuildDurableBannerAsync(resp.IsSuccessStatusCode, _isLocked, _isLocked ? "Server Login & MFA Required to Unlock" : "Authenticated Online Session", cancellationToken);
        }
        catch (HttpRequestException) { return await BuildDurableBannerAsync(false, _isLocked, "Offline - Server Reauthentication Required", cancellationToken); }
    }

    public async Task<OfflineCopySummary?> HydrateOfflineCopyAsync(CancellationToken cancellationToken)
    {
        using var resp = await api.GetAsync("/api/v1/offline-copy", cancellationToken);
        if (!resp.IsSuccessStatusCode) return ClearAndReturnNull();
        var dto = await resp.Content.ReadFromJsonAsync<ApiOfflineCopyDto>(cancellationToken);
        if (dto is null || dto.AccountId == Guid.Empty || string.IsNullOrWhiteSpace(dto.DeviceId)) return ClearAndReturnNull();
        if (_lastOfflineCopy is not null && _lastOfflineCopy.AccountId != dto.AccountId) _items.Clear();
        _lastOfflineCopy = dto;
        _cachedKeys = (dto.ReceiptKeys ?? []).Select(MapReceiptKey).ToArray();
        if (durableStore is not null) await durableStore.UpdateOfflineCacheAsync(dto, cancellationToken);
        return BuildOfflineCopySummary(dto);
    }

    private OfflineCopySummary? ClearAndReturnNull()
    {
        ClearCachedIdentity();
        return null;
    }

    private OfflineCopySummary BuildOfflineCopySummary(ApiOfflineCopyDto dto) =>
        new(dto.AccountId, dto.DeviceId, dto.LastOnlineAuthUtc, dto.UnlockExpiresUtc,
            dto.Patients?.Length ?? 0, dto.Appointments?.Length ?? 0, dto.Treatments?.Length ?? 0, _cachedKeys.Length);

    public async Task ClearLocalIdentityStateAsync(CancellationToken cancellationToken)
    {
        _isLocked = true;
        ClearCachedIdentity();
        if (durableStore is not null) await durableStore.LockWorkspaceAsync(cancellationToken);
    }

    public async Task<UiActionFeedback> BootstrapDurableOfflineAsync(
        Guid expectedAccountId, string passphrase, IReadOnlyList<string> roles, CancellationToken cancellationToken)
    {
        ClearCachedIdentity();
        if (durableStore is null || string.IsNullOrWhiteSpace(passphrase)) return new(true, "Offline bootstrap skipped.");
        if (expectedAccountId == Guid.Empty || roles.Count == 0) return new(false, "Authenticated account and roles are required.");
        var hydrated = await HydrateOfflineCopyAsync(cancellationToken);
        if (hydrated is null || _lastOfflineCopy is null || _lastOfflineCopy.AccountId != expectedAccountId) return ClearAndFailBootstrap();
        return await durableStore.BootstrapOfflinePartitionAsync(
            _lastOfflineCopy.AccountId, _lastOfflineCopy.DeviceId, roles, passphrase, _lastOfflineCopy.LastOnlineAuthUtc, _lastOfflineCopy, cancellationToken);
    }

    private UiActionFeedback ClearAndFailBootstrap()
    {
        ClearCachedIdentity();
        return new(false, "Unable to hydrate authenticated server offline copy.");
    }

    public async Task<UiActionFeedback> UnlockOfflineVaultAsync(
        Guid accountId, IReadOnlyList<string> roles, string passphrase, CancellationToken cancellationToken)
    {
        if (durableStore is null) return new(false, "Durable offline store unavailable.");
        if (accountId == Guid.Empty || roles.Count == 0 || string.IsNullOrWhiteSpace(passphrase))
            return new(false, "Account, roles, and vault passphrase are required.");
        var result = await durableStore.UnlockOfflineWorkspaceAsync(accountId, roles, passphrase, cancellationToken);
        if (result.Succeeded) _isLocked = false;
        return result;
    }

    public async Task<ColdStartOfflineUnlockResult> UnlockColdStartOfflineAsync(
        Guid accountId, string passphrase, CancellationToken cancellationToken)
    {
        if (durableStore is null) return new(false, "Durable offline store unavailable.", null);
        if (accountId == Guid.Empty || string.IsNullOrWhiteSpace(passphrase))
            return new(false, "Valid Account ID and local vault passphrase are required.", null);
        var result = await durableStore.UnlockColdStartOfflineWorkspaceAsync(accountId, passphrase, cancellationToken);
        if (result.Succeeded) _isLocked = false;
        return result;
    }

    public async Task<IReadOnlyList<PatientViewModel>> ReadCachedOfflinePatientsAsync(string? query, CancellationToken cancellationToken)
    {
        if (durableStore is null) return [];
        var cached = await durableStore.ReadCachedOfflineCopyAsync(cancellationToken);
        if (!cached.Ok || cached.Payload is not JsonElement root || !root.TryGetProperty("patients", out var list) || list.ValueKind != JsonValueKind.Array)
            return [];
        var trimmed = (query ?? string.Empty).Trim();
        return list.EnumerateArray().Select(MapCachedPatient).Where(p => p is not null && MatchesPatientQuery(p, trimmed)).Cast<PatientViewModel>().ToArray();
    }

    public async Task<UiActionFeedback> EnqueueOfflineOperationAsync(SyncOperationEnvelopeInput input, string summaryLabel, CancellationToken cancellationToken)
    {
        if (durableStore is not null) return await durableStore.EnqueueDurableOperationAsync(input, summaryLabel, cancellationToken);
        EnsurePendingEntry(input);
        return new(true, "Queued pending operation.");
    }

    public async Task<UiActionFeedback> SyncAllPendingAsync(CancellationToken cancellationToken)
    {
        if (durableStore is null) return new(false, "Durable offline store unavailable.");
        var pending = (await durableStore.ListDurableOperationsAsync(cancellationToken)).Where(e => e.State == "pending").ToArray();
        if (pending.Length == 0) return new(true, "No pending offline operations to sync.");
        var synced = 0;
        var conflicts = 0;
        foreach (var item in pending) (synced, conflicts) = await SyncSingleDurableItemAsync(item, synced, conflicts, cancellationToken);
        return new(conflicts == 0 && synced == pending.Length, $"Synced {synced}/{pending.Length} operation(s); {conflicts} conflict(s).", conflicts > 0);
    }

    private async Task<(int Synced, int Conflicts)> SyncSingleDurableItemAsync(DurableOutboxEntryMetadata item, int synced, int conflicts, CancellationToken ct)
    {
        var dec = await durableStore!.DecryptDurableOperationAsync(item.OperationId, ct);
        if (!dec.Ok || dec.Payload is null || string.IsNullOrEmpty(dec.OperationType) || string.IsNullOrEmpty(dec.DeviceId)
            || !long.TryParse(dec.ExpectedRowVersion, NumberStyles.None, CultureInfo.InvariantCulture, out var ver))
            return (synced, conflicts);
        var input = new SyncOperationEnvelopeInput(item.OperationId, dec.AuthorAccountId, dec.DeviceId, dec.OperationType, dec.ResourceId, ver, dec.Payload);
        var res = await SubmitSyncOperationAsync(input, ct);
        return (synced + (res.Succeeded ? 1 : 0), conflicts + (res.IsConflict ? 1 : 0));
    }

    public async Task<UiActionFeedback> SubmitSyncOperationAsync(SyncOperationEnvelopeInput input, CancellationToken cancellationToken)
    {
        EnsurePendingEntry(input);
        var wire = new ApiSyncWireEnvelope(
            input.OperationId, input.AuthorAccountId, input.DeviceId, input.OperationType,
            input.ResourceId, input.ExpectedRowVersion.ToString(CultureInfo.InvariantCulture), input.Payload);
        using var resp = await api.SendWithCsrfAsync(HttpMethod.Post, "/api/v1/sync/operations", wire, cancellationToken);
        if (resp.StatusCode == HttpStatusCode.OK) return await HandleReceiptResponseAsync(input, resp, cancellationToken);
        if (resp.StatusCode == HttpStatusCode.Conflict) return await HandleProtocolConflictAsync(resp, cancellationToken);
        return MapNonSuccessSyncStatus(resp.StatusCode);
    }

    public async Task<UiActionFeedback> MarkConflictReviewedAsync(Guid operationId, CancellationToken cancellationToken)
    {
        if (durableStore is not null)
            return await durableStore.MarkConflictReviewedAsync(operationId, cancellationToken)
                ? new(true, "Conflict marked reviewed.")
                : new(false, "Conflict item not found.");
        var removed = _items.RemoveAll(i => i.OperationId == operationId && i.State == "conflict");
        return removed > 0 ? new(true, "Conflict marked reviewed.") : new(false, "Conflict item not found.");
    }

    private async Task<UiActionFeedback> HandleReceiptResponseAsync(
        SyncOperationEnvelopeInput input, HttpResponseMessage resp, CancellationToken ct)
    {
        var envelope = await TryReadReceiptEnvelopeAsync(resp, ct);
        if (envelope is null) return new(false, "Invalid sync receipt payload; operation remains pending.");
        var keys = await ResolveVerificationKeysAsync(ct);
        if (keys.Length == 0) return new(false, "Receipt verification keys unavailable; operation remains pending.");
        var check = durableStore is not null
            ? await durableStore.ApplyVerifiedReceiptAsync(input.OperationId, envelope, keys, _utcNow(), ct)
            : await _verifier.VerifyAsync(envelope, keys, input, _utcNow(), ct);
        if (!check.IsValid || check.Outcome is not ("accepted" or "conflict")) return new(false, $"Receipt verification failed ({check.FailureReason}); operation remains pending.");
        return ApplyVerifiedReceipt(input, check);
    }

    private UiActionFeedback ApplyVerifiedReceipt(SyncOperationEnvelopeInput input, ReceiptVerificationResult check)
    {
        _items.RemoveAll(i => i.OperationId == input.OperationId);
        if (check.Outcome == "conflict")
        {
            _items.Add(new(input.OperationId, input.OperationType, $"{input.OperationType} ({input.ResourceId:D})",
                "conflict", "Verified signed server conflict; manual review required.", check.ServerRowVersion));
            return new(false, "Signed server conflict verified; review required.", IsConflict: true);
        }
        return new(true, "Sync operation accepted and ES256 receipt verified.");
    }

    private async Task<SyncReceiptKeyViewModel[]> ResolveVerificationKeysAsync(CancellationToken ct)
    {
        if (_cachedKeys.Length > 0) return _cachedKeys;
        using var resp = await api.GetAsync("/api/v1/sync/receipt-keys", ct);
        if (!resp.IsSuccessStatusCode) return [];
        var dtos = await resp.Content.ReadFromJsonAsync<ApiReceiptKeyDto[]>(ct) ?? [];
        _cachedKeys = dtos.Select(MapReceiptKey).ToArray();
        return _cachedKeys;
    }

    private static async Task<SignedReceiptEnvelopeViewModel?> TryReadReceiptEnvelopeAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        try
        {
            var env = await resp.Content.ReadFromJsonAsync<SignedReceiptEnvelopeViewModel>(ct);
            return env is null || string.IsNullOrWhiteSpace(env.Payload) || string.IsNullOrWhiteSpace(env.Signature) ? null : env;
        }
        catch (JsonException) { return null; }
    }

    private static async Task<UiActionFeedback> HandleProtocolConflictAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        var code = await TryReadErrorCodeAsync(resp, ct);
        var message = code switch
        {
            "payload_hash_mismatch" => "Protocol conflict (409): operation ID reused with modified payload; operation remains pending.",
            "operation_identity_mismatch" => "Protocol conflict (409): account or device identity mismatch; operation remains pending.",
            _ => "Protocol conflict (409): operation rejected by server; operation remains pending."
        };
        return new(false, message, IsConflict: false);
    }

    private static async Task<string?> TryReadErrorCodeAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        try
        {
            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return doc.RootElement.TryGetProperty("error", out var prop) ? prop.GetString() : null;
        }
        catch (JsonException) { return null; }
    }

    private void EnsurePendingEntry(SyncOperationEnvelopeInput input)
    {
        if (_items.Any(i => i.OperationId == input.OperationId)) return;
        _items.Add(new(input.OperationId, input.OperationType, $"{input.OperationType} ({input.ResourceId:D})", "pending", null, null));
    }

    private static SyncReceiptKeyViewModel MapReceiptKey(ApiReceiptKeyDto d) =>
        new(d.KeyId, d.PublicJwk, d.NotBeforeUtc, d.ExpiresUtc);

    private static UiActionFeedback MapNonSuccessSyncStatus(HttpStatusCode code) => code switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new(false, "Online reauthentication required for sync."),
        HttpStatusCode.ServiceUnavailable => new(false, "Receipt signing temporarily unavailable (503); operation remains pending."),
        _ => new(false, "Sync operation rejected; operation remains pending.")
    };

    private async Task<OfflineBannerState> BuildDurableBannerAsync(bool isOnline, bool isLocked, string message, CancellationToken ct)
    {
        _isLocked = isLocked;
        if (durableStore is null) return BuildState(isOnline, message);
        var sec = await durableStore.GetSecurityStateAsync(ct);
        var effectiveLocked = isOnline ? _isLocked : !sec.HasUnlockedSession;
        var text = sec.BannerMessage ?? message;
        return new(isOnline, effectiveLocked, sec.OfflineWindowExpired, sec.NewWritesBlocked, sec.PendingCount, sec.ConflictCount, text);
    }

    private void ClearCachedIdentity()
    {
        _lastOfflineCopy = null;
        _cachedKeys = [];
        _items.Clear();
    }

    private static PatientViewModel? MapCachedPatient(JsonElement el)
    {
        if (!el.TryGetProperty("patient_id", out var idProp) || !Guid.TryParse(idProp.GetString(), out var id)) return null;
        var ver = ReadRowVersion(el);
        return new(id, ReadText(el, "clinic_number") ?? string.Empty, ReadText(el, "full_name") ?? string.Empty,
            ReadText(el, "phone"), ReadText(el, "date_of_birth"), ReadText(el, "notes_non_clinical"),
            el.TryGetProperty("is_active", out var a) && a.ValueKind == JsonValueKind.True, ver);
    }

    private static long ReadRowVersion(JsonElement el) =>
        el.TryGetProperty("row_version", out var v) && long.TryParse(v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            ? parsed : 1L;

    private static string? ReadText(JsonElement el, string name) =>
        el.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;

    private static bool MatchesPatientQuery(PatientViewModel p, string q) =>
        string.IsNullOrEmpty(q)
        || p.FullName.Contains(q, StringComparison.OrdinalIgnoreCase)
        || p.ClinicNumber.Contains(q, StringComparison.OrdinalIgnoreCase)
        || (p.Phone?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);

    private static PendingSyncItemViewModel MapDurableEntry(DurableOutboxEntryMetadata e) =>
        new(e.OperationId, e.OperationType, e.SummaryLabel, e.State, e.ConflictDetail, e.ServerRowVersion, e.ConflictReviewed);

    private OfflineBannerState BuildState(bool isOnline, string message) =>
        new(isOnline, _isLocked, OfflineWindowExpired: false, NewOfflineWritesBlocked: false,
            _items.Count(i => i.State == "pending"), _items.Count(i => i.State == "conflict"), message);
}

public static class ClinicApiUiServiceExtensions
{
    public static IServiceCollection AddClinicUiApiServices(this IServiceCollection services)
    {
        services.AddScoped<IClinicApiClient, HttpClinicApiClient>();
        services.AddScoped<ISyncReceiptVerifier, NativeEs256SyncReceiptVerifier>();
        services.AddScoped<IClinicAuthUiService, ApiClinicAuthUiService>();
        services.AddScoped<IPatientUiService, ApiPatientUiService>();
        services.AddScoped<ICatalogueUiService, ApiCatalogueUiService>();
        services.AddScoped<IAppointmentUiService, ApiAppointmentUiService>();
        services.AddScoped<IOfflineSyncUiService>(provider => new ApiOfflineSyncUiService(provider.GetRequiredService<IClinicApiClient>(),
            provider.GetRequiredService<ISyncReceiptVerifier>(), browserLock: provider.GetService<IClinicUiOfflineLock>(),
            durableStore: provider.GetService<IClinicOfflineWorkspaceStore>()));
        return services;
    }
}

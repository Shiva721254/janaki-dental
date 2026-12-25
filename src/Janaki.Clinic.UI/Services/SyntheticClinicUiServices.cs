using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Clinic.UI.Services;

public sealed class SyntheticClinicAuthUiService : IClinicAuthUiService
{
    private static readonly ClinicSessionViewModel PreviewSession = new(
        true,
        Guid.Parse("50000000-0000-0000-0000-000000000001"),
        "preview.receptionist",
        ["Receptionist"],
        ["appointments.read", "appointments.write", "catalogue.read", "catalogue.write"],
        "SYNTH-DEV-01");

    private bool _authenticated = true;

    public Task<ClinicSessionViewModel> GetCurrentSessionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_authenticated ? PreviewSession : ClinicSessionViewModel.Unauthenticated);
    }

    public Task<UiActionFeedback> LoginAsync(LoginFormModel form, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(form.Username) || string.IsNullOrWhiteSpace(form.Password))
            return Task.FromResult(new UiActionFeedback(false, "Username and password are required."));
        _authenticated = true;
        return Task.FromResult(new UiActionFeedback(true, "Synthetic preview session unlocked."));
    }

    public Task LogoutAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _authenticated = false;
        return Task.CompletedTask;
    }
}

public sealed class SyntheticPatientUiService : IPatientUiService
{
    private readonly List<PatientViewModel> _patients =
    [
        new(Guid.Parse("10000000-0000-0000-0000-000000000001"), "SYN-001", "Aarav Synthetic", "+977-9800000001", "1992-04-12", "Prefers morning slot", true, 1L),
        new(Guid.Parse("10000000-0000-0000-0000-000000000002"), "SYN-002", "Sita Synthetic", "+977-9800000002", "1988-11-03", "Wheelchair accessible chair", true, 2L)
    ];

    public Task<IReadOnlyList<PatientViewModel>> SearchAsync(string? query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var trimmed = (query ?? string.Empty).Trim();
        IReadOnlyList<PatientViewModel> matches = string.IsNullOrEmpty(trimmed)
            ? _patients.ToArray()
            : _patients.Where(p => MatchesQuery(p, trimmed)).ToArray();
        return Task.FromResult(matches);
    }

    public Task<UiActionFeedback> SaveAsync(PatientFormModel form, Guid? editingPatientId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(form.FullName) || string.IsNullOrWhiteSpace(form.ClinicNumber))
            return Task.FromResult(new UiActionFeedback(false, "Clinic number and full name are required."));
        return Task.FromResult(editingPatientId is null ? RegisterSynthetic(form) : UpdateSynthetic(form, editingPatientId.Value));
    }

    public Task<UiActionFeedback> DeactivateAsync(Guid patientId, long expectedRowVersion, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var idx = _patients.FindIndex(p => p.PatientId == patientId);
        if (idx < 0) return Task.FromResult(new UiActionFeedback(false, "Patient record not found."));
        _patients[idx] = _patients[idx] with { IsActive = false, RowVersion = expectedRowVersion + 1L };
        return Task.FromResult(new UiActionFeedback(true, "Deactivated synthetic patient."));
    }

    private UiActionFeedback RegisterSynthetic(PatientFormModel form)
    {
        var created = new PatientViewModel(Guid.NewGuid(), form.ClinicNumber.Trim(), form.FullName.Trim(), form.Phone.Trim(), form.DateOfBirth.Trim(), form.NonClinicalNotes.Trim(), true, 1L);
        _patients.Add(created);
        return new UiActionFeedback(true, $"Registered synthetic patient {created.ClinicNumber}.");
    }

    private UiActionFeedback UpdateSynthetic(PatientFormModel form, Guid editingId)
    {
        var idx = _patients.FindIndex(p => p.PatientId == editingId);
        if (idx < 0) return new UiActionFeedback(false, "Patient record not found.");
        var prev = _patients[idx];
        _patients[idx] = prev with { FullName = form.FullName.Trim(), Phone = form.Phone.Trim(), DateOfBirth = form.DateOfBirth.Trim(), NonClinicalNotes = form.NonClinicalNotes.Trim(), RowVersion = prev.RowVersion + 1L };
        return new UiActionFeedback(true, $"Updated demographics for {prev.ClinicNumber}.");
    }

    private static bool MatchesQuery(PatientViewModel p, string q) =>
        p.FullName.Contains(q, StringComparison.OrdinalIgnoreCase)
        || p.ClinicNumber.Contains(q, StringComparison.OrdinalIgnoreCase)
        || (p.Phone?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
}

public sealed class SyntheticCatalogueUiService : ICatalogueUiService
{
    private readonly List<TreatmentViewModel> _items =
    [
        new(Guid.Parse("20000000-0000-0000-0000-000000000001"), "CONS-01", "General Consultation", 20, 500.00m, "NPR 500.00", true, 1L),
        new(Guid.Parse("20000000-0000-0000-0000-000000000002"), "SCAL-01", "Ultrasonic Scaling", 30, 1500.00m, "NPR 1,500.00", true, 1L),
        new(Guid.Parse("20000000-0000-0000-0000-000000000003"), "FILL-01", "Composite Filling", 45, 2500.00m, "NPR 2,500.00", true, 2L),
        new(Guid.Parse("20000000-0000-0000-0000-000000000004"), "LEG-01", "Legacy Amalgam Check", 30, 1000.00m, "NPR 1,000.00", false, 3L)
    ];

    public Task<IReadOnlyList<TreatmentViewModel>> ListAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<TreatmentViewModel> list = includeInactive ? _items.ToArray() : _items.Where(t => t.IsActive).ToArray();
        return Task.FromResult(list);
    }

    public Task<UiActionFeedback> SaveAsync(TreatmentFormModel form, Guid? editingTreatmentId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var formatted = string.Format(CultureInfo.InvariantCulture, "NPR {0:N2}", form.DefaultFeeNpr);
        var next = new TreatmentViewModel(editingTreatmentId ?? Guid.NewGuid(), form.Code.Trim(), form.Name.Trim(), form.DefaultDurationMinutes, form.DefaultFeeNpr, formatted, true, form.ExpectedRowVersion + 1L);
        _items.RemoveAll(t => t.TreatmentId == next.TreatmentId);
        _items.Add(next);
        return Task.FromResult(new UiActionFeedback(true, $"Saved synthetic treatment {next.Code}."));
    }

    public Task<UiActionFeedback> SetActiveAsync(Guid treatmentId, bool active, long expectedRowVersion, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var idx = _items.FindIndex(t => t.TreatmentId == treatmentId);
        if (idx < 0) return Task.FromResult(new UiActionFeedback(false, "Treatment not found."));
        _items[idx] = _items[idx] with { IsActive = active, RowVersion = expectedRowVersion + 1L };
        return Task.FromResult(new UiActionFeedback(true, active ? "Reactivated treatment." : "Deactivated treatment."));
    }
}

public sealed class SyntheticAppointmentUiService : IAppointmentUiService
{
    private static readonly Guid DentistA = Guid.Parse("60000000-0000-0000-0000-000000000001");
    private readonly List<AppointmentViewModel> _appointments =
    [
        new(Guid.Parse("30000000-0000-0000-0000-000000000001"), Guid.Parse("10000000-0000-0000-0000-000000000001"), DentistA, Guid.Parse("20000000-0000-0000-0000-000000000002"), "Aarav Synthetic", "Ultrasonic Scaling", 1, "2027-03-10", "09:00", "09:30", "scheduled", false, null, 1L),
        new(Guid.Parse("30000000-0000-0000-0000-000000000002"), Guid.Parse("10000000-0000-0000-0000-000000000002"), DentistA, Guid.Parse("20000000-0000-0000-0000-000000000003"), "Sita Synthetic", "Composite Filling", 1, "2027-03-10", "09:15", "10:00", "conflict", true, "Chair 1 overlap detected with 09:00–09:30 slot.", 1L),
        new(Guid.Parse("30000000-0000-0000-0000-000000000003"), Guid.Parse("10000000-0000-0000-0000-000000000002"), DentistA, Guid.Parse("20000000-0000-0000-0000-000000000001"), "Sita Synthetic", "General Consultation", 2, "2027-03-12", "11:00", "11:20", "scheduled", false, null, 1L)
    ];

    public Task<IReadOnlyList<AppointmentViewModel>> ListScheduleAsync(string viewMode, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<AppointmentViewModel> result = string.Equals(viewMode, "daily", StringComparison.OrdinalIgnoreCase)
            ? _appointments.Where(a => a.ClinicDate == "2027-03-10").ToArray()
            : _appointments.ToArray();
        return Task.FromResult(result);
    }

    public Task<UiActionFeedback> SubmitBookingAsync(AppointmentBookingInput input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var overlaps = _appointments.Any(a => a.ClinicDate == input.ClinicDate && a.ChairNumber == input.ChairNumber && a.StartTimeLabel == input.StartTimeLabel && a.Status == "scheduled");
        if (overlaps) return Task.FromResult(new UiActionFeedback(false, $"Visible conflict: Chair {input.ChairNumber} already booked at {input.StartTimeLabel}.", IsConflict: true));
        _appointments.Add(new(Guid.NewGuid(), input.PatientId, input.DentistAccountId, input.TreatmentId, "Synthetic Patient", "Scheduled", input.ChairNumber, input.ClinicDate, input.StartTimeLabel, input.EndTimeLabel, "scheduled", false, null, 1L));
        return Task.FromResult(new UiActionFeedback(true, $"Queued synthetic appointment on Chair {input.ChairNumber} at {input.StartTimeLabel}."));
    }

    public Task<UiActionFeedback> RescheduleAsync(Guid appointmentId, long expectedRowVersion, AppointmentBookingInput input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var idx = _appointments.FindIndex(a => a.AppointmentId == appointmentId);
        if (idx < 0) return Task.FromResult(new UiActionFeedback(false, "Appointment not found."));
        _appointments[idx] = _appointments[idx] with { ChairNumber = input.ChairNumber, ClinicDate = input.ClinicDate, StartTimeLabel = input.StartTimeLabel, EndTimeLabel = input.EndTimeLabel, RowVersion = expectedRowVersion + 1L };
        return Task.FromResult(new UiActionFeedback(true, "Rescheduled synthetic appointment."));
    }

    public Task<UiActionFeedback> ChangeStatusAsync(Guid appointmentId, long expectedRowVersion, string status, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var idx = _appointments.FindIndex(a => a.AppointmentId == appointmentId);
        if (idx < 0) return Task.FromResult(new UiActionFeedback(false, "Appointment not found."));
        _appointments[idx] = _appointments[idx] with { Status = status, RowVersion = expectedRowVersion + 1L };
        return Task.FromResult(new UiActionFeedback(true, $"Updated synthetic appointment to {status}."));
    }
}

public sealed class SyntheticOfflineSyncUiService : IOfflineSyncUiService
{
    private bool _isLocked;
    private readonly List<PendingSyncItemViewModel> _items =
    [
        new(Guid.Parse("40000000-0000-0000-0000-000000000001"), "patient.update", "SYN-001 demographic update", "pending", null, null),
        new(Guid.Parse("40000000-0000-0000-0000-000000000002"), "appointment.create", "Chair 1 — 2027-03-10 09:15", "conflict", "Server rejected overlapping chair reservation (409 Conflict).", "2")
    ];

    public Task<OfflineBannerState> GetBannerStateAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(BuildState());
    }

    public Task<IReadOnlyList<PendingSyncItemViewModel>> ListPendingAndConflictsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<PendingSyncItemViewModel>>(_items.ToArray());
    }

    public Task<OfflineBannerState> RequestLockAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _isLocked = true;
        return Task.FromResult(BuildState());
    }

    public Task<OfflineBannerState> RequestReauthenticateAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _isLocked = false;
        return Task.FromResult(BuildState());
    }

    public Task<OfflineCopySummary?> HydrateOfflineCopyAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<OfflineCopySummary?>(new(Guid.Parse("50000000-0000-0000-0000-000000000001"), "SYNTH-DEV-01", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(24), 2, 3, 4, 1));
    }

    public Task ClearLocalIdentityStateAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _isLocked = true;
        return Task.CompletedTask;
    }

    public Task<UiActionFeedback> BootstrapDurableOfflineAsync(
        Guid expectedAccountId, string passphrase, IReadOnlyList<string> roles, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new UiActionFeedback(expectedAccountId != Guid.Empty, "Synthetic preview offline partition ready."));
    }

    public Task<UiActionFeedback> UnlockOfflineVaultAsync(
        Guid accountId, IReadOnlyList<string> roles, string passphrase, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _isLocked = false;
        return Task.FromResult(new UiActionFeedback(true, "Synthetic preview offline vault unlocked."));
    }

    public Task<ColdStartOfflineUnlockResult> UnlockColdStartOfflineAsync(
        Guid accountId, string passphrase, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new ColdStartOfflineUnlockResult(false, "Offline cold-start unlock is disabled in synthetic preview.", null));
    }

    public Task<IReadOnlyList<PatientViewModel>> ReadCachedOfflinePatientsAsync(string? query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<PatientViewModel>>([]);
    }

    public Task<UiActionFeedback> EnqueueOfflineOperationAsync(SyncOperationEnvelopeInput input, string summaryLabel, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _items.Add(new(input.OperationId, input.OperationType, summaryLabel, "pending", null, null));
        return Task.FromResult(new UiActionFeedback(true, "Queued synthetic offline operation."));
    }

    public Task<UiActionFeedback> SyncAllPendingAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new UiActionFeedback(true, "Synced synthetic pending items."));
    }

    public Task<UiActionFeedback> SubmitSyncOperationAsync(SyncOperationEnvelopeInput input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _items.Add(new(input.OperationId, input.OperationType, input.OperationType, "pending", null, null));
        return Task.FromResult(new UiActionFeedback(true, "Queued synthetic sync operation."));
    }

    public Task<UiActionFeedback> MarkConflictReviewedAsync(Guid operationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var removed = _items.RemoveAll(i => i.OperationId == operationId && i.State == "conflict");
        return Task.FromResult(removed > 0
            ? new UiActionFeedback(true, "Conflict marked reviewed; no silent overwrite occurred.")
            : new UiActionFeedback(false, "Conflict item not found."));
    }

    private OfflineBannerState BuildState() =>
        new(
            IsOnline: false,
            IsLocked: _isLocked,
            OfflineWindowExpired: false,
            NewOfflineWritesBlocked: false,
            PendingSyncCount: _items.Count(i => i.State == "pending"),
            ConflictCount: _items.Count(i => i.State == "conflict"),
            StatusMessage: _isLocked ? "Session Locked — Reauthentication Required" : "Offline Preview Mode (Synthetic Data)");
}

public static class ClinicUiServiceExtensions
{
    public static IServiceCollection AddClinicUiPreviewServices(this IServiceCollection services)
    {
        services.AddScoped<IClinicAuthUiService, SyntheticClinicAuthUiService>();
        services.AddScoped<IPatientUiService, SyntheticPatientUiService>();
        services.AddScoped<ICatalogueUiService, SyntheticCatalogueUiService>();
        services.AddScoped<IAppointmentUiService, SyntheticAppointmentUiService>();
        services.AddScoped<IOfflineSyncUiService, SyntheticOfflineSyncUiService>();
        return services;
    }
}

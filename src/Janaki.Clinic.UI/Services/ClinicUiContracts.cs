namespace Janaki.Clinic.UI.Services;

public sealed record ClinicSessionViewModel(
    bool IsAuthenticated,
    Guid AccountId,
    string Username,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    string? DeviceId)
{
    public static ClinicSessionViewModel Unauthenticated { get; } =
        new(false, Guid.Empty, string.Empty, [], [], null);

    public bool HasPermission(string permission) =>
        IsAuthenticated && Permissions.Contains(permission, StringComparer.OrdinalIgnoreCase);
}

public sealed class LoginFormModel
{
    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string MfaCode { get; set; } = string.Empty;

    public string DeviceId { get; set; } = string.Empty;

    public string DeviceCredential { get; set; } = string.Empty;
}

public sealed record PatientViewModel(
    Guid PatientId,
    string ClinicNumber,
    string FullName,
    string? Phone,
    string? DateOfBirth,
    string? NonClinicalNotes,
    bool IsActive,
    long RowVersion);

public sealed class PatientFormModel
{
    public string ClinicNumber { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public string DateOfBirth { get; set; } = string.Empty;

    public string NonClinicalNotes { get; set; } = string.Empty;

    public long ExpectedRowVersion { get; set; } = 1L;

    public bool ConfirmDuplicate { get; set; }
}

public sealed record UiActionFeedback(bool Succeeded, string Message, bool IsConflict = false);

public sealed record TreatmentViewModel(
    Guid TreatmentId,
    string Code,
    string Name,
    int DefaultDurationMinutes,
    decimal DefaultFeeNpr,
    string FormattedFeeNpr,
    bool IsActive,
    long RowVersion);

public sealed class TreatmentFormModel
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int DefaultDurationMinutes { get; set; } = 30;

    public decimal DefaultFeeNpr { get; set; } = 500.00m;

    public long ExpectedRowVersion { get; set; } = 1L;
}

public sealed record AppointmentViewModel(
    Guid AppointmentId,
    Guid PatientId,
    Guid DentistAccountId,
    Guid? TreatmentId,
    string PatientDisplayName,
    string TreatmentName,
    int ChairNumber,
    string ClinicDate,
    string StartTimeLabel,
    string EndTimeLabel,
    string Status,
    bool HasConflict,
    string? ConflictReason,
    long RowVersion);

public sealed record AppointmentBookingInput(
    Guid PatientId,
    Guid DentistAccountId,
    Guid? TreatmentId,
    int ChairNumber,
    string ClinicDate,
    string StartTimeLabel,
    string EndTimeLabel);

public sealed record SyncOperationEnvelopeInput(
    Guid OperationId,
    Guid AuthorAccountId,
    string DeviceId,
    string OperationType,
    Guid ResourceId,
    long ExpectedRowVersion,
    object Payload);

public sealed record OfflineCopySummary(
    Guid AccountId,
    string DeviceId,
    DateTimeOffset LastOnlineAuthUtc,
    DateTimeOffset UnlockExpiresUtc,
    int PatientCount,
    int AppointmentCount,
    int TreatmentCount,
    int VerificationKeyCount);

public sealed record PendingSyncItemViewModel(
    Guid OperationId,
    string OperationType,
    string SummaryLabel,
    string State,
    string? ConflictDetail,
    string? ServerRowVersion);

public sealed record OfflineBannerState(
    bool IsOnline,
    bool IsLocked,
    bool OfflineWindowExpired,
    bool NewOfflineWritesBlocked,
    int PendingSyncCount,
    int ConflictCount,
    string StatusMessage);

public interface IClinicAuthUiService
{
    Task<ClinicSessionViewModel> GetCurrentSessionAsync(CancellationToken cancellationToken);

    Task<UiActionFeedback> LoginAsync(LoginFormModel form, CancellationToken cancellationToken);

    Task LogoutAsync(CancellationToken cancellationToken);
}

public interface IPatientUiService
{
    Task<IReadOnlyList<PatientViewModel>> SearchAsync(string? query, CancellationToken cancellationToken);

    Task<UiActionFeedback> SaveAsync(PatientFormModel form, Guid? editingPatientId, CancellationToken cancellationToken);

    Task<UiActionFeedback> DeactivateAsync(Guid patientId, long expectedRowVersion, CancellationToken cancellationToken);
}

public interface ICatalogueUiService
{
    Task<IReadOnlyList<TreatmentViewModel>> ListAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<UiActionFeedback> SaveAsync(TreatmentFormModel form, Guid? editingTreatmentId, CancellationToken cancellationToken);

    Task<UiActionFeedback> SetActiveAsync(Guid treatmentId, bool active, long expectedRowVersion, CancellationToken cancellationToken);
}

public interface IAppointmentUiService
{
    Task<IReadOnlyList<AppointmentViewModel>> ListScheduleAsync(string viewMode, CancellationToken cancellationToken);

    Task<UiActionFeedback> SubmitBookingAsync(AppointmentBookingInput input, CancellationToken cancellationToken);

    Task<UiActionFeedback> RescheduleAsync(Guid appointmentId, long expectedRowVersion, AppointmentBookingInput input, CancellationToken cancellationToken);

    Task<UiActionFeedback> ChangeStatusAsync(Guid appointmentId, long expectedRowVersion, string status, CancellationToken cancellationToken);
}

public interface IOfflineSyncUiService
{
    Task<OfflineBannerState> GetBannerStateAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<PendingSyncItemViewModel>> ListPendingAndConflictsAsync(CancellationToken cancellationToken);

    Task<OfflineBannerState> RequestLockAsync(CancellationToken cancellationToken);

    Task<OfflineBannerState> RequestReauthenticateAsync(CancellationToken cancellationToken);

    Task<OfflineCopySummary?> HydrateOfflineCopyAsync(CancellationToken cancellationToken);

    Task<UiActionFeedback> SubmitSyncOperationAsync(SyncOperationEnvelopeInput input, CancellationToken cancellationToken);

    Task<UiActionFeedback> MarkConflictReviewedAsync(Guid operationId, CancellationToken cancellationToken);
}

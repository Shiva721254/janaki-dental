namespace Janaki.Clinic.UI.Services;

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
    string FormattedFeeNpr,
    bool IsActive,
    long RowVersion);

public sealed record AppointmentViewModel(
    Guid AppointmentId,
    Guid PatientId,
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

public interface IPatientUiService
{
    Task<IReadOnlyList<PatientViewModel>> SearchAsync(string? query, CancellationToken cancellationToken);

    Task<UiActionFeedback> SaveAsync(PatientFormModel form, Guid? editingPatientId, CancellationToken cancellationToken);
}

public interface ICatalogueUiService
{
    Task<IReadOnlyList<TreatmentViewModel>> ListAsync(bool includeInactive, CancellationToken cancellationToken);
}

public interface IAppointmentUiService
{
    Task<IReadOnlyList<AppointmentViewModel>> ListScheduleAsync(string viewMode, CancellationToken cancellationToken);

    Task<UiActionFeedback> SubmitBookingAsync(Guid patientId, string treatmentName, int chairNumber, string startTimeLabel, CancellationToken cancellationToken);
}

public interface IOfflineSyncUiService
{
    Task<OfflineBannerState> GetBannerStateAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<PendingSyncItemViewModel>> ListPendingAndConflictsAsync(CancellationToken cancellationToken);

    Task<OfflineBannerState> RequestLockAsync(CancellationToken cancellationToken);

    Task<OfflineBannerState> RequestReauthenticateAsync(CancellationToken cancellationToken);

    Task<UiActionFeedback> MarkConflictReviewedAsync(Guid operationId, CancellationToken cancellationToken);
}

namespace Janaki.Contracts;

public static class OfflineCopyPolicy
{
    public const int ScheduleDays = 7;
    public const int MaximumRecords = 1000;
    public static TimeSpan AuthenticationWindow => TimeSpan.FromHours(24);
}

public sealed class OfflineCopyLimitException() : InvalidOperationException("Offline copy exceeds the bounded record limit.");

public interface IPatientOfflineReadPort
{
    Task<IReadOnlyList<PatientDetailsDto>> ReadForOfflineAsync(Guid actor, IReadOnlyCollection<Guid> patientIds, CancellationToken ct);
}

public interface IAppointmentOfflineReadPort
{
    Task<IReadOnlyList<AppointmentDto>> ReadOfflineScheduleAsync(Guid actor, DateOnly firstDay, CancellationToken ct);
}

public interface IOfflineCopyService
{
    Task<OfflineCopyDto> GetAsync(string sessionToken, CancellationToken ct);
}

public sealed record OfflineCopyDto(Guid AccountId, string DeviceId, IReadOnlyList<string> Roles,
    DateTimeOffset LastOnlineAuthUtc, DateTimeOffset UnlockExpiresUtc, DateTimeOffset CachedUtc,
    DateOnly ScheduleStart, DateOnly ScheduleEndExclusive,
    IReadOnlyList<OfflinePatientDto> Patients, IReadOnlyList<OfflineAppointmentDto> Appointments,
    IReadOnlyList<OfflineTreatmentDto> Treatments, IReadOnlyList<SyncReceiptVerificationKey> ReceiptKeys)
{
    public override string ToString() => "OfflineCopyDto { [REDACTED] }";
}

public sealed record OfflinePatientDto(Guid PatientId, string ClinicNumber, string FullName, string? Phone,
    DateOnly? DateOfBirth, string NotesNonClinical, bool IsActive, string RowVersion)
{
    public override string ToString() => "OfflinePatientDto { [REDACTED] }";
}

public sealed record OfflineAppointmentDto(Guid AppointmentId, Guid PatientId, Guid DentistAccountId, Guid? TreatmentId,
    int ChairNumber, DateTimeOffset StartUtc, DateTimeOffset EndUtc, string Status, string RowVersion);

public sealed record OfflineTreatmentDto(Guid TreatmentId, string Code, string Name, int DefaultDurationMinutes,
    string DefaultFeeNpr, bool IsActive, string RowVersion);

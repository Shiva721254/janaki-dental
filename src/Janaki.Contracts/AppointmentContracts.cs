namespace Janaki.Contracts;

public static class AppointmentStatus
{
    public const string Scheduled = "scheduled";
    public const string Completed = "completed";
    public const string Cancelled = "cancelled";
    public const string NoShow = "no_show";
}

public sealed record AppointmentSlot(Guid DentistAccountId, Guid? TreatmentId, int ChairNumber,
    DateTimeOffset StartUtc, DateTimeOffset EndUtc);

public sealed record CreateAppointmentRequest(Guid AppointmentId, Guid PatientId, AppointmentSlot Slot);

public sealed record RescheduleAppointmentRequest(long ExpectedRowVersion, AppointmentSlot Slot);

public sealed record ChangeAppointmentStatusRequest(long ExpectedRowVersion, string Status);

public sealed record AppointmentRecord(Guid AppointmentId, Guid PatientId, Guid DentistAccountId, Guid? TreatmentId,
    int ChairNumber, DateTimeOffset StartUtc, DateTimeOffset EndUtc, string Status, long RowVersion);

public sealed record AppointmentDto(Guid AppointmentId, Guid PatientId, Guid DentistAccountId, Guid? TreatmentId,
    int ChairNumber, DateTimeOffset StartUtc, DateTimeOffset EndUtc, string Status, long RowVersion);

public sealed record AppointmentChairConflict(int ChairNumber, DateTimeOffset StartUtc, DateTimeOffset EndUtc);

public sealed record AppointmentMutationResult(string Outcome, AppointmentDto? Appointment = null, AppointmentChairConflict? ChairConflict = null);

public enum AppointmentWriteOutcome
{
    Applied = 1,
    VersionConflict = 2,
    ChairConflict = 3
}

public interface IAppointmentRepository
{
    Task<AppointmentRecord?> FindAsync(Guid appointmentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<AppointmentRecord>> ListAsync(DateTimeOffset startUtc, DateTimeOffset endUtc,
        Guid? dentistAccountId, CancellationToken cancellationToken, int? limit = null);
    Task<AppointmentWriteOutcome> TryInsertAsync(AppointmentRecord appointment, CancellationToken cancellationToken);
    Task<AppointmentWriteOutcome> TryUpdateAsync(AppointmentRecord appointment, long expectedRowVersion,
        CancellationToken cancellationToken);
}

public interface IAppointmentManagementPort
{
    Task<AppointmentDto?> GetAsync(Guid actorAccountId, Guid appointmentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<BookableDentistDto>> ListBookableDentistsAsync(Guid actorAccountId, CancellationToken cancellationToken);
    Task<IReadOnlyList<AppointmentDto>> ListDayAsync(Guid actorAccountId, DateOnly clinicDate, CancellationToken cancellationToken);
    Task<AppointmentMutationResult> CreateAsync(Guid actorAccountId, CreateAppointmentRequest request, CancellationToken cancellationToken);
    Task<AppointmentMutationResult> RescheduleAsync(Guid actorAccountId, Guid appointmentId,
        RescheduleAppointmentRequest request, CancellationToken cancellationToken);
    Task<AppointmentMutationResult> ChangeStatusAsync(Guid actorAccountId, Guid appointmentId,
        ChangeAppointmentStatusRequest request, CancellationToken cancellationToken);
}

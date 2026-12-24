namespace Janaki.Contracts;

public abstract record OfflineMutation(Guid ResourceId);
public sealed record SyncPatientCreate(CreatePatientRequest Request) : OfflineMutation(Request.PatientId);
public sealed record SyncPatientUpdate(Guid PatientId, UpdatePatientRequest Request) : OfflineMutation(PatientId);
public sealed record SyncPatientDeactivate(Guid PatientId, long ExpectedRowVersion) : OfflineMutation(PatientId);
public sealed record SyncAppointmentCreate(CreateAppointmentRequest Request) : OfflineMutation(Request.AppointmentId);
public sealed record SyncAppointmentReschedule(Guid AppointmentId, RescheduleAppointmentRequest Request) : OfflineMutation(AppointmentId);
public sealed record SyncAppointmentStatus(Guid AppointmentId, ChangeAppointmentStatusRequest Request) : OfflineMutation(AppointmentId);

public sealed record SyncBusinessOutcome(string Outcome, long? RowVersion);

// Server-only prepared operation: canonical fields and the module-owned mutation share the same normalization.
public sealed record PreparedSyncMutation(CanonicalSyncOperation Canonical, Func<CancellationToken, Task<SyncBusinessOutcome>> ApplyAsync);

public interface ISyncMutationParticipant
{
    bool Supports(OfflineMutation mutation);
    Task<PreparedSyncMutation> PrepareAsync(Guid actorAccountId, OfflineMutation mutation, CancellationToken cancellationToken);
}

public sealed record SyncOperationRequest(Guid OperationId, Guid AuthorAccountId, string DeviceId, OfflineMutation Mutation)
{
    public override string ToString() => "SyncOperationRequest { [REDACTED] }";
}

public sealed record SyncOperationResult(string Status, SignedSyncReceipt? Receipt = null);

public interface ISyncOperationService
{
    Task<SyncOperationResult> ProcessAsync(string sessionToken, SyncOperationRequest request, CancellationToken cancellationToken);
}

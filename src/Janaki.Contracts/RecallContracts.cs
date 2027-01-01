namespace Janaki.Contracts;

public static class RecallStatus
{
    public const string Pending = "pending";
    public const string Contacted = "contacted";
    public const string Scheduled = "scheduled";
    public const string Dismissed = "dismissed";
}

public sealed record CreateRecallReminderRequest(
    Guid RecallId,
    Guid PatientId,
    DateOnly DueDate,
    string Reason,
    string? Notes = null)
{
    public override string ToString() => $"CreateRecallReminderRequest {{ RecallId = {RecallId}, PatientId = {PatientId}, DueDate = {DueDate} }}";
}

public sealed record UpdateRecallStatusRequest(string Status, string? Notes = null);

public sealed record RecallReminderRecord(
    Guid RecallId,
    Guid PatientId,
    DateOnly DueDate,
    string Reason,
    string Status,
    string? Notes,
    Guid CreatedByAccountId,
    DateTimeOffset CreatedUtc,
    Guid? UpdatedByAccountId,
    DateTimeOffset? UpdatedUtc);

public sealed record RecallReminderDto(
    Guid RecallId,
    Guid PatientId,
    DateOnly DueDate,
    bool IsOverdue,
    string Reason,
    string Status,
    string? Notes,
    Guid CreatedByAccountId,
    DateTimeOffset CreatedUtc,
    Guid? UpdatedByAccountId,
    DateTimeOffset? UpdatedUtc);

public sealed record RecallMutationResult(string Outcome, RecallReminderDto? Recall = null);

public interface IRecallReminderRepository
{
    Task<RecallReminderRecord?> FindAsync(Guid recallId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RecallReminderRecord>> ListDueUpToAsync(DateOnly upToDate, CancellationToken cancellationToken);
    Task<IReadOnlyList<RecallReminderRecord>> ListByPatientAsync(Guid patientId, CancellationToken cancellationToken);
    Task<bool> TryInsertAsync(RecallReminderRecord record, CancellationToken cancellationToken);
    Task<bool> TryUpdateStatusAsync(
        Guid recallId,
        string newStatus,
        string? notes,
        Guid actorAccountId,
        DateTimeOffset updatedUtc,
        CancellationToken cancellationToken);
}

public interface IRecallReminderPort
{
    Task<IReadOnlyList<RecallReminderDto>> ListDueAsync(Guid actorAccountId, DateOnly upToDate, CancellationToken cancellationToken);
    Task<IReadOnlyList<RecallReminderDto>> ListByPatientAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken);
    Task<RecallMutationResult> CreateAsync(Guid actorAccountId, CreateRecallReminderRequest request, CancellationToken cancellationToken);
    Task<RecallMutationResult> UpdateStatusAsync(Guid actorAccountId, Guid recallId, UpdateRecallStatusRequest request, CancellationToken cancellationToken);
}

using System.Globalization;
using Janaki.Contracts;

namespace Janaki.Modules.Appointments;

internal sealed class RecallReminderService(
    IRecallReminderRepository repository,
    IPatientSummaryPort patients,
    IPatientAssignmentPort assignments,
    IStaffAccountStore staffAccounts,
    IAuthorizationPort authorization,
    IActivityAuditPort audit,
    IClinicClock clock) : IRecallReminderPort
{
    private static readonly HashSet<string> ValidStatuses = new(StringComparer.Ordinal)
    {
        RecallStatus.Pending, RecallStatus.Contacted, RecallStatus.Scheduled, RecallStatus.Dismissed
    };

    public async Task<IReadOnlyList<RecallReminderDto>> ListDueAsync(
        Guid actorAccountId, DateOnly upToDate, CancellationToken cancellationToken)
    {
        var resource = upToDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var actor = await RequirePermissionAsync(actorAccountId, ClinicPermissions.AppointmentsRead, "appointments.recall.list_due", resource, cancellationToken);
        var rows = await repository.ListDueUpToAsync(upToDate, cancellationToken);
        await AuditAsync(actorAccountId, "appointments.recall.list_due", resource, "allowed", cancellationToken);
        return MapOrdered(await FilterReadableAsync(actor, rows, cancellationToken));
    }

    public async Task<IReadOnlyList<RecallReminderDto>> ListByPatientAsync(
        Guid actorAccountId, Guid patientId, CancellationToken cancellationToken)
    {
        var resource = patientId.ToString();
        var actor = await RequirePermissionAsync(actorAccountId, ClinicPermissions.AppointmentsRead, "appointments.recall.list_patient", resource, cancellationToken);
        var rows = await repository.ListByPatientAsync(patientId, cancellationToken);
        await AuditAsync(actorAccountId, "appointments.recall.list_patient", resource, "allowed", cancellationToken);
        return MapOrdered(await FilterReadableAsync(actor, rows, cancellationToken));
    }

    public async Task<RecallMutationResult> CreateAsync(
        Guid actorAccountId, CreateRecallReminderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await RequirePermissionAsync(actorAccountId, ClinicPermissions.AppointmentsWrite, "appointments.recall.create", request.RecallId.ToString(), cancellationToken);
        ValidateCreateRequest(request);
        var patient = await patients.FindAsync(actorAccountId, request.PatientId, cancellationToken);
        if (patient is null)
            return await FinishAsync(actorAccountId, "appointments.recall.create", request.RecallId, new("patient_not_found"), cancellationToken);
        return await InsertRecallAsync(actorAccountId, request, cancellationToken);
    }

    public async Task<RecallMutationResult> UpdateStatusAsync(
        Guid actorAccountId, Guid recallId, UpdateRecallStatusRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await RequirePermissionAsync(actorAccountId, ClinicPermissions.AppointmentsWrite, "appointments.recall.status", recallId.ToString(), cancellationToken);
        var status = ValidateStatus(request.Status);
        var updated = await repository.TryUpdateStatusAsync(recallId, status, TrimOrNull(request.Notes), actorAccountId, clock.UtcNow, cancellationToken);
        if (!updated) return await FinishAsync(actorAccountId, "appointments.recall.status", recallId, new("not_found"), cancellationToken);
        var record = await repository.FindAsync(recallId, cancellationToken);
        return await FinishAsync(actorAccountId, "appointments.recall.status", recallId, new("accepted", record is null ? null : ToDto(record)), cancellationToken);
    }

    private async Task<RecallMutationResult> InsertRecallAsync(
        Guid actorAccountId, CreateRecallReminderRequest request, CancellationToken ct)
    {
        var record = new RecallReminderRecord(
            request.RecallId, request.PatientId, request.DueDate, request.Reason.Trim(),
            RecallStatus.Pending, TrimOrNull(request.Notes), actorAccountId, clock.UtcNow, null, null);
        if (!await repository.TryInsertAsync(record, ct))
            return await FinishAsync(actorAccountId, "appointments.recall.create", request.RecallId, new("duplicate_recall"), ct);
        return await FinishAsync(actorAccountId, "appointments.recall.create", request.RecallId, new("accepted", ToDto(record)), ct);
    }

    private static void ValidateCreateRequest(CreateRecallReminderRequest request)
    {
        if (request.RecallId == Guid.Empty) throw new ArgumentException("invalid_recall_id", nameof(request));
        if (request.PatientId == Guid.Empty) throw new ArgumentException("invalid_patient_id", nameof(request));
        if (string.IsNullOrWhiteSpace(request.Reason)) throw new ArgumentException("invalid_recall_reason", nameof(request));
    }

    private static string ValidateStatus(string status)
    {
        var trimmed = status?.Trim() ?? string.Empty;
        if (!ValidStatuses.Contains(trimmed)) throw new ArgumentException("invalid_recall_status", nameof(status));
        return trimmed;
    }

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private async Task<IReadOnlyList<RecallReminderRecord>> FilterReadableAsync(
        StaffAccountRecord actor, IReadOnlyList<RecallReminderRecord> rows, CancellationToken ct)
    {
        var seesAll = !actor.Roles.Contains(ClinicRole.Dentist) || authorization.HasPermission(actor.Roles, ClinicPermissions.AppointmentsWrite);
        if (seesAll) return rows;
        var assigned = await assignments.GetAssignedPatientIdsAsync(actor.AccountId, ct);
        return rows.Where(row => assigned.Contains(row.PatientId)).ToArray();
    }

    private RecallReminderDto[] MapOrdered(IReadOnlyList<RecallReminderRecord> rows)
    {
        var todayNpt = TodayNpt();
        return rows.OrderBy(r => r.DueDate).ThenBy(r => r.CreatedUtc).Select(r => ToDto(r, todayNpt)).ToArray();
    }

    private RecallReminderDto ToDto(RecallReminderRecord record) => ToDto(record, TodayNpt());

    private static RecallReminderDto ToDto(RecallReminderRecord r, DateOnly todayNpt) => new(
        r.RecallId, r.PatientId, r.DueDate,
        string.Equals(r.Status, RecallStatus.Pending, StringComparison.Ordinal) && r.DueDate < todayNpt,
        r.Reason, r.Status, r.Notes, r.CreatedByAccountId, r.CreatedUtc, r.UpdatedByAccountId, r.UpdatedUtc);

    private DateOnly TodayNpt() => DateOnly.FromDateTime(clock.ToClinicTime(clock.UtcNow).DateTime);

    private async Task<StaffAccountRecord> RequirePermissionAsync(
        Guid actorAccountId, string permission, string action, string resourceId, CancellationToken ct)
    {
        var actor = await staffAccounts.FindByIdAsync(actorAccountId, ct);
        var allowed = actor is not null && actor.IsActive && authorization.HasPermission(actor.Roles, permission);
        if (allowed) return actor!;
        await AuditAsync(actorAccountId, action, resourceId, "denied", ct);
        throw new UnauthorizedAccessException("appointments_recall_access_denied");
    }

    private async Task<RecallMutationResult> FinishAsync(
        Guid actorAccountId, string action, Guid recallId, RecallMutationResult result, CancellationToken ct)
    {
        await AuditAsync(actorAccountId, action, recallId.ToString(), result.Outcome, ct);
        return result;
    }

    private Task AuditAsync(Guid actorAccountId, string action, string resourceId, string outcome, CancellationToken ct) =>
        audit.RecordAsync(actorAccountId, action, "recall_reminder", resourceId, outcome, ct);
}

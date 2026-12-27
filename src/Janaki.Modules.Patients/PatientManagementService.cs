using Janaki.Contracts;
using Janaki.Modules.Patients.Domain;

namespace Janaki.Modules.Patients;

internal sealed partial class PatientManagementService(
    IPatientRepository repository,
    IPatientAssignmentPort assignments,
    IStaffAccountManagementPort staff,
    IActivityAuditPort audit,
    IClinicClock clock,
    IClinicTransactionScope transaction) : IPatientManagementPort, IPatientSummaryPort, ISyncMutationParticipant, IPatientOfflineReadPort
{
    private const int SearchLimit = 50;

    public async Task<PatientDetailsDto?> GetAsync(Guid actorAccountId, Guid patientId, CancellationToken ct)
    {
        var access = await ResolveAccessAsync(actorAccountId, ct);
        if (!await CanReadAsync(access, actorAccountId, patientId, ct))
            await DenyAsync(actorAccountId, "patient.read", patientId, ct);
        return await transaction.ExecuteAsync(token => ReadAuditedAsync(actorAccountId, patientId, token), ct);
    }

    public async Task<PatientSummaryDto?> FindAsync(Guid actorAccountId, Guid patientId, CancellationToken ct)
    {
        var patient = await GetAsync(actorAccountId, patientId, ct);
        return patient is null ? null : new(patient.PatientId, patient.ClinicNumber, patient.FullName, patient.IsActive);
    }

    public async Task<PatientSummaryDto?> FindForBookingAsync(Guid actorAccountId, Guid patientId, CancellationToken ct)
    {
        await RequireManageAsync(actorAccountId, "patient.read", patientId, ct);
        var record = await repository.FindForBookingAsync(patientId, ct);
        await AuditAsync(actorAccountId, "patient.read", patientId, record is null ? "not_found" : "allowed", ct);
        return record is null ? null : new(record.PatientId, record.ClinicNumber, record.FullName, record.IsActive);
    }

    public async Task<IReadOnlyList<PatientDetailsDto>> SearchAsync(Guid actorAccountId, string search, CancellationToken ct)
    {
        var access = await ResolveAccessAsync(actorAccountId, ct);
        if (access == PatientRegistryAccess.Denied)
            await DenyAsync(actorAccountId, "patient.search", Guid.NewGuid(), ct);
        var criteria = PatientRules.NormalizeSearch(search);
        var ids = access == PatientRegistryAccess.AssignedRead ? await assignments.GetAssignedPatientIdsAsync(actorAccountId, ct) : null;
        return await transaction.ExecuteAsync(token => SearchAuditedAsync(actorAccountId, criteria, ids, token), ct);
    }

    public async Task<PatientMutationResult> CreateAsync(Guid actorAccountId, CreatePatientRequest request, CancellationToken ct)
    {
        await RequireManageAsync(actorAccountId, "patient.create", request.PatientId, ct);
        var patient = PatientAggregate.Create(request, clock.UtcNow, ClinicToday());
        return await transaction.ExecuteAsync(token => CreateCoreAsync(actorAccountId, patient, request.ConfirmDuplicate, token), ct);
    }

    public async Task<PatientMutationResult> UpdateAsync(Guid actorAccountId, Guid patientId, UpdatePatientRequest request, CancellationToken ct)
    {
        await RequireManageAsync(actorAccountId, "patient.update", patientId, ct);
        return await transaction.ExecuteAsync(token => UpdateCoreAsync(actorAccountId, patientId, request, token), ct);
    }

    public async Task<PatientMutationResult> DeactivateAsync(Guid actorAccountId, Guid patientId, long expectedRowVersion, CancellationToken ct)
    {
        await RequireManageAsync(actorAccountId, "patient.deactivate", patientId, ct);
        return await transaction.ExecuteAsync(token => DeactivateCoreAsync(actorAccountId, patientId, expectedRowVersion, token), ct);
    }

    private async Task<PatientDetailsDto?> ReadAuditedAsync(Guid actor, Guid id, CancellationToken ct)
    {
        var record = await repository.FindAsync(id, ct);
        await AuditAsync(actor, "patient.read", id, record is null ? "not_found" : "allowed", ct);
        return record is null ? null : new PatientAggregate(record).ToDto();
    }

    private async Task<IReadOnlyList<PatientDetailsDto>> SearchAuditedAsync(Guid actor, PatientSearchCriteria criteria,
        IReadOnlyCollection<Guid>? ids, CancellationToken ct)
    {
        var records = await repository.SearchAsync(criteria, ids, SearchLimit, ct);
        await AuditAsync(actor, "patient.search", Guid.NewGuid(), "allowed", ct);
        foreach (var record in records)
            await AuditAsync(actor, "patient.read", record.PatientId, "allowed", ct);
        return records.Select(record => new PatientAggregate(record).ToDto()).ToArray();
    }

    private async Task<PatientMutationResult> CreateCoreAsync(Guid actor, PatientAggregate patient, bool confirm, CancellationToken ct)
    {
        var id = patient.Record.PatientId;
        var duplicates = await FindDuplicatesAsync(actor, patient.Record, ct);
        if (duplicates.Count > 0 && !confirm)
            return await FinishAsync(actor, "patient.create", id, "duplicate_warning", null, duplicates, ct);
        var saved = await repository.TryInsertAsync(patient.Record, ct);
        return await SaveOutcomeAsync(actor, "patient.create", patient, saved, ct);
    }

    private async Task<PatientMutationResult> UpdateCoreAsync(Guid actor, Guid id, UpdatePatientRequest request, CancellationToken ct)
    {
        var record = await repository.FindAsync(id, ct);
        if (record is null) return await FinishAsync(actor, "patient.update", id, "not_found", null, [], ct);
        var changed = new PatientAggregate(record).Update(request, clock.UtcNow, ClinicToday());
        if (changed is null) return await FinishAsync(actor, "patient.update", id, "conflict", null, [], ct);
        return await PersistUpdateAsync(actor, changed, request, ct);
    }

    private async Task<PatientMutationResult> PersistUpdateAsync(Guid actor, PatientAggregate changed, UpdatePatientRequest request, CancellationToken ct)
    {
        var duplicates = await FindDuplicatesAsync(actor, changed.Record, ct);
        if (duplicates.Count > 0 && !request.ConfirmDuplicate)
            return await FinishAsync(actor, "patient.update", changed.Record.PatientId, "duplicate_warning", null, duplicates, ct);
        var saved = await repository.TryUpdateAsync(changed.Record, request.ExpectedRowVersion, ct);
        return await SaveOutcomeAsync(actor, "patient.update", changed, saved, ct);
    }

    private async Task<PatientMutationResult> DeactivateCoreAsync(Guid actor, Guid id, long expectedVersion, CancellationToken ct)
    {
        var record = await repository.FindAsync(id, ct);
        if (record is null) return await FinishAsync(actor, "patient.deactivate", id, "not_found", null, [], ct);
        var changed = new PatientAggregate(record).Deactivate(expectedVersion, clock.UtcNow);
        if (changed is null) return await FinishAsync(actor, "patient.deactivate", id, "conflict", null, [], ct);
        var saved = await repository.TryUpdateAsync(changed.Record, expectedVersion, ct);
        return await SaveOutcomeAsync(actor, "patient.deactivate", changed, saved, ct);
    }

    private async Task<IReadOnlyList<Guid>> FindDuplicatesAsync(Guid actor, PatientRecord patient, CancellationToken ct)
    {
        var criteria = new PatientSearchCriteria(patient.FullName, patient.Phone);
        var matches = await repository.SearchAsync(criteria, null, SearchLimit, ct);
        var ids = matches.Where(match => match.PatientId != patient.PatientId).Select(match => match.PatientId).ToArray();
        foreach (var duplicate in ids)
            await AuditAsync(actor, "patient.read", duplicate, "duplicate_check", ct);
        return ids;
    }

    private Task<PatientMutationResult> SaveOutcomeAsync(Guid actor, string action, PatientAggregate patient, bool saved, CancellationToken ct) =>
        FinishAsync(actor, action, patient.Record.PatientId, saved ? "accepted" : "conflict", saved ? patient.ToDto() : null, [], ct);

    private async Task<PatientMutationResult> FinishAsync(Guid actor, string action, Guid id, string outcome,
        PatientDetailsDto? patient, IReadOnlyList<Guid> duplicates, CancellationToken ct)
    {
        await AuditAsync(actor, action, id, outcome, ct);
        return new PatientMutationResult(outcome, patient, duplicates);
    }

    private async Task<PatientRegistryAccess> ResolveAccessAsync(Guid actor, CancellationToken ct) =>
        PatientRegistryPolicy.Resolve(await staff.GetAccountSummaryAsync(actor, ct));

    private async Task<bool> CanReadAsync(PatientRegistryAccess access, Guid actor, Guid id, CancellationToken ct)
    {
        if (access == PatientRegistryAccess.Manage) return true;
        if (access != PatientRegistryAccess.AssignedRead) return false;
        return (await assignments.GetAssignedPatientIdsAsync(actor, ct)).Contains(id);
    }

    private async Task RequireManageAsync(Guid actor, string action, Guid id, CancellationToken ct)
    {
        if (await ResolveAccessAsync(actor, ct) != PatientRegistryAccess.Manage)
            await DenyAsync(actor, action, id, ct);
    }

    private async Task DenyAsync(Guid actor, string action, Guid id, CancellationToken ct)
    {
        await AuditAsync(actor, action, id, "denied", ct);
        throw new UnauthorizedAccessException("patient_access_denied");
    }

    private Task AuditAsync(Guid actor, string action, Guid id, string outcome, CancellationToken ct) =>
        audit.RecordAsync(actor, action, "patient", id.ToString(), outcome, ct);

    private DateOnly ClinicToday() => DateOnly.FromDateTime(clock.ToClinicTime(clock.UtcNow).DateTime);
}

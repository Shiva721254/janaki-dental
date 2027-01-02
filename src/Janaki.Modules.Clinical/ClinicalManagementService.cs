using Janaki.Contracts;

namespace Janaki.Modules.Clinical;

internal sealed partial class ClinicalManagementService(
    IClinicalRepository repository,
    IClinicalImageStoragePort imageStorage,
    IPatientSummaryPort patients,
    IStaffAccountStore staffAccounts,
    IAuthorizationPort authorization,
    IActivityAuditPort audit,
    IClinicClock clock) : IClinicalManagementPort
{
    public async Task<IReadOnlyList<MedicalHistoryEntryDto>> ListMedicalHistoryAsync(
        Guid actorAccountId, Guid patientId, CancellationToken ct)
    {
        await RequirePatientReadAsync(actorAccountId, patientId,
            "clinical.history.read", "medical_history", ct);
        var rows = await repository.ListMedicalHistoryAsync(patientId, ct);
        await AuditAsync(actorAccountId, "clinical.history.read", "medical_history", patientId.ToString(), "allowed", ct);
        return rows.Select(ClinicalMappers.ToDto).ToArray();
    }

    public async Task<ClinicalMutationResult<MedicalHistoryEntryDto>> RecordMedicalHistoryAsync(
        Guid actorAccountId, RecordMedicalHistoryRequest request, CancellationToken ct)
    {
        await RequirePermissionAsync(actorAccountId, ClinicPermissions.ClinicalWrite,
            "clinical.history.record", "medical_history", request.EntryId.ToString(), ct);
        if (!await PatientExistsAsync(actorAccountId, request.PatientId, ct))
            return await FailAsync<MedicalHistoryEntryDto>(actorAccountId, "clinical.history.record",
                "medical_history", request.EntryId.ToString(), "patient_not_found", null, ct);
        return await RecordMedicalHistoryCoreAsync(actorAccountId, request, ct);
    }

    public async Task<IReadOnlyList<DentalChartEntryDto>> ListDentalChartAsync(
        Guid actorAccountId, Guid patientId, CancellationToken ct)
    {
        await RequirePatientReadAsync(actorAccountId, patientId,
            "clinical.chart.read", "dental_chart", ct);
        var rows = await repository.ListDentalChartAsync(patientId, ct);
        await AuditAsync(actorAccountId, "clinical.chart.read", "dental_chart", patientId.ToString(), "allowed", ct);
        return rows.Select(ClinicalMappers.ToDto).ToArray();
    }

    public async Task<ClinicalMutationResult<DentalChartEntryDto>> RecordDentalChartEntryAsync(
        Guid actorAccountId, RecordDentalChartEntryRequest request, CancellationToken ct)
    {
        await RequirePermissionAsync(actorAccountId, ClinicPermissions.ClinicalWrite,
            "clinical.chart.record", "dental_chart", request.EntryId.ToString(), ct);
        if (!await PatientExistsAsync(actorAccountId, request.PatientId, ct))
            return await FailAsync<DentalChartEntryDto>(actorAccountId, "clinical.chart.record",
                "dental_chart", request.EntryId.ToString(), "patient_not_found", null, ct);
        return await RecordDentalChartCoreAsync(actorAccountId, request, ct);
    }

    private async Task<ClinicalMutationResult<MedicalHistoryEntryDto>> RecordMedicalHistoryCoreAsync(
        Guid actor, RecordMedicalHistoryRequest req, CancellationToken ct)
    {
        var error = ClinicalValidators.ValidateMedicalHistory(req);
        if (error is not null)
            return await FailAsync<MedicalHistoryEntryDto>(actor, "clinical.history.record",
                "medical_history", req.EntryId.ToString(), "validation_failed", error, ct);
        if (!await ReconciledHistoryMatchesAsync(req.ReconcilesEntryId, req.PatientId, ct))
            return await FailAsync<MedicalHistoryEntryDto>(actor, "clinical.history.record",
                "medical_history", req.EntryId.ToString(), "validation_failed", "reconciles_entry_mismatch", ct);
        return await InsertMedicalHistoryAsync(actor, req, ct);
    }

    private async Task<ClinicalMutationResult<MedicalHistoryEntryDto>> InsertMedicalHistoryAsync(
        Guid actor, RecordMedicalHistoryRequest req, CancellationToken ct)
    {
        var record = BuildMedicalHistoryRecord(actor, req);
        var inserted = await repository.TryInsertMedicalHistoryAsync(record, ct);
        var outcome = inserted ? "accepted" : "duplicate_entry";
        await AuditAsync(actor, "clinical.history.record", "medical_history", record.EntryId.ToString(), outcome, ct);
        return new(outcome, inserted ? ClinicalMappers.ToDto(record) : null);
    }

    private MedicalHistoryEntryRecord BuildMedicalHistoryRecord(Guid actor, RecordMedicalHistoryRequest req) => new(
        req.EntryId, req.PatientId, ClinicalValidators.TrimEmpty(req.Category),
        ClinicalValidators.TrimEmpty(req.Status), ClinicalValidators.TrimEmpty(req.Summary),
        ClinicalValidators.TrimEmpty(req.Source), req.ObservedDate,
        ClinicalValidators.TrimOrNull(req.ReasonIfUnknown), req.ReconcilesEntryId,
        actor, clock.UtcNow);

    private async Task<bool> ReconciledHistoryMatchesAsync(Guid? reconcilesId, Guid patientId, CancellationToken ct)
    {
        if (!reconcilesId.HasValue) return true;
        var prior = await repository.FindMedicalHistoryAsync(reconcilesId.Value, ct);
        return prior is not null && prior.PatientId == patientId;
    }

    private async Task<ClinicalMutationResult<DentalChartEntryDto>> RecordDentalChartCoreAsync(
        Guid actor, RecordDentalChartEntryRequest req, CancellationToken ct)
    {
        var error = ClinicalValidators.ValidateDentalChart(req);
        if (error is not null)
            return await FailAsync<DentalChartEntryDto>(actor, "clinical.chart.record",
                "dental_chart", req.EntryId.ToString(), "validation_failed", error, ct);
        if (!await CorrectedChartMatchesAsync(req.CorrectsEntryId, req.PatientId, ct))
            return await FailAsync<DentalChartEntryDto>(actor, "clinical.chart.record",
                "dental_chart", req.EntryId.ToString(), "validation_failed", "corrects_entry_mismatch", ct);
        return await InsertDentalChartAsync(actor, req, ct);
    }

    private async Task<ClinicalMutationResult<DentalChartEntryDto>> InsertDentalChartAsync(
        Guid actor, RecordDentalChartEntryRequest req, CancellationToken ct)
    {
        var record = BuildDentalChartRecord(actor, req);
        var inserted = await repository.TryInsertDentalChartEntryAsync(record, ct);
        var outcome = inserted ? "accepted" : "duplicate_entry";
        await AuditAsync(actor, "clinical.chart.record", "dental_chart", record.EntryId.ToString(), outcome, ct);
        return new(outcome, inserted ? ClinicalMappers.ToDto(record) : null);
    }

    private DentalChartEntryRecord BuildDentalChartRecord(Guid actor, RecordDentalChartEntryRequest req) => new(
        req.EntryId, req.PatientId, req.FdiToothNumber, req.FdiToothNumber >= 51,
        ClinicalValidators.TrimEmpty(req.Surface), ClinicalValidators.TrimEmpty(req.FindingKind),
        ClinicalValidators.TrimEmpty(req.FindingLabel), ClinicalValidators.TrimEmpty(req.Notes),
        req.CorrectsEntryId, ClinicalValidators.TrimOrNull(req.CorrectionReason),
        actor, clock.UtcNow);

    private async Task<bool> CorrectedChartMatchesAsync(Guid? correctsId, Guid patientId, CancellationToken ct)
    {
        if (!correctsId.HasValue) return true;
        var target = await repository.FindDentalChartEntryAsync(correctsId.Value, ct);
        return target is not null && target.PatientId == patientId;
    }

    private async Task RequirePermissionAsync(
        Guid actorId, string permission, string action, string resourceType, string resourceId, CancellationToken ct)
    {
        var actor = await staffAccounts.FindByIdAsync(actorId, ct);
        var allowed = actor is not null && actor.IsActive && authorization.HasPermission(actor.Roles, permission);
        if (allowed) return;
        await AuditAsync(actorId, action, resourceType, resourceId, "denied", ct);
        throw new UnauthorizedAccessException("clinical_access_denied");
    }

    private async Task RequirePatientReadAsync(
        Guid actorId, Guid patientId, string action, string resourceType, CancellationToken ct)
    {
        await RequirePermissionAsync(actorId, ClinicPermissions.ClinicalRead, action, resourceType, patientId.ToString(), ct);
        await RequirePatientAccessAsync(actorId, patientId, ct);
    }

    // The Patients module decides who may open this patient, and audits a refusal.
    private async Task RequirePatientAccessAsync(Guid actorId, Guid patientId, CancellationToken ct)
    {
        if (!await PatientExistsAsync(actorId, patientId, ct))
            throw new UnauthorizedAccessException("patient_access_denied");
    }

    private async Task<bool> PatientExistsAsync(Guid actorId, Guid patientId, CancellationToken ct) =>
        await patients.FindAsync(actorId, patientId, ct) is not null;

    private async Task<ClinicalMutationResult<T>> FailAsync<T>(
        Guid actorId, string action, string resourceType, string resourceId,
        string outcome, string? detail, CancellationToken ct)
    {
        await AuditAsync(actorId, action, resourceType, resourceId, outcome, ct);
        return new(outcome, default, detail);
    }

    private Task AuditAsync(
        Guid actorId, string action, string resourceType, string resourceId, string outcome, CancellationToken ct) =>
        audit.RecordAsync(actorId, action, resourceType, resourceId, outcome, ct);
}

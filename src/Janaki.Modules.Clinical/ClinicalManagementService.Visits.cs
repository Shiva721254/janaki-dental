using Janaki.Contracts;

namespace Janaki.Modules.Clinical;

internal sealed partial class ClinicalManagementService
{
    public async Task<IReadOnlyList<ClinicalVisitDto>> ListVisitsAsync(
        Guid actorAccountId, Guid patientId, CancellationToken ct)
    {
        await RequirePatientReadAsync(actorAccountId, patientId,
            "clinical.visit.read", "clinical_visit", ct);
        var rows = await repository.ListVisitsAsync(patientId, ct);
        await AuditAsync(actorAccountId, "clinical.visit.read", "clinical_visit", patientId.ToString(), "allowed", ct);
        return rows.Select(ClinicalMappers.ToDto).ToArray();
    }

    public async Task<ClinicalMutationResult<ClinicalVisitDto>> CreateVisitAsync(
        Guid actorAccountId, CreateClinicalVisitRequest request, CancellationToken ct)
    {
        await RequirePermissionAsync(actorAccountId, ClinicPermissions.ClinicalWrite,
            "clinical.visit.create", "clinical_visit", request.VisitId.ToString(), ct);
        if (!await PatientExistsAsync(actorAccountId, request.PatientId, ct))
            return await FailAsync<ClinicalVisitDto>(actorAccountId, "clinical.visit.create",
                "clinical_visit", request.VisitId.ToString(), "patient_not_found", null, ct);
        return await CreateVisitCoreAsync(actorAccountId, request, ct);
    }

    public async Task<ClinicalMutationResult<ClinicalVisitDto>> UpdateVisitDraftAsync(
        Guid actorAccountId, Guid visitId, UpdateClinicalVisitDraftRequest request, CancellationToken ct)
    {
        await RequirePermissionAsync(actorAccountId, ClinicPermissions.ClinicalWrite,
            "clinical.visit.update", "clinical_visit", visitId.ToString(), ct);
        var existing = await repository.FindVisitAsync(visitId, ct);
        if (existing is null)
            return await FailAsync<ClinicalVisitDto>(actorAccountId, "clinical.visit.update",
                "clinical_visit", visitId.ToString(), "not_found", null, ct);
        await RequirePatientAccessAsync(actorAccountId, existing.PatientId, ct);
        return await UpdateVisitDraftCoreAsync(actorAccountId, existing, request, ct);
    }

    public async Task<ClinicalMutationResult<ClinicalVisitDto>> FinalizeVisitAsync(
        Guid actorAccountId, Guid visitId, FinalizeClinicalVisitRequest request, CancellationToken ct)
    {
        await RequirePermissionAsync(actorAccountId, ClinicPermissions.ClinicalWrite,
            "clinical.visit.finalize", "clinical_visit", visitId.ToString(), ct);
        var existing = await repository.FindVisitAsync(visitId, ct);
        if (existing is null)
            return await FailAsync<ClinicalVisitDto>(actorAccountId, "clinical.visit.finalize",
                "clinical_visit", visitId.ToString(), "not_found", null, ct);
        await RequirePatientAccessAsync(actorAccountId, existing.PatientId, ct);
        return await FinalizeVisitCoreAsync(actorAccountId, existing, request.ExpectedRowVersion, ct);
    }

    public async Task<ClinicalMutationResult<ClinicalVisitDto>> AppendVisitAmendmentAsync(
        Guid actorAccountId, Guid visitId, AppendVisitAmendmentRequest request, CancellationToken ct)
    {
        await RequirePermissionAsync(actorAccountId, ClinicPermissions.ClinicalWrite,
            "clinical.visit.amend", "clinical_visit", visitId.ToString(), ct);
        if (request.AmendmentId == Guid.Empty || string.IsNullOrWhiteSpace(request.Reason))
            return await FailAsync<ClinicalVisitDto>(actorAccountId, "clinical.visit.amend",
                "clinical_visit", visitId.ToString(), "validation_failed", "amendment_reason_required", ct);
        return await AppendVisitAmendmentCoreAsync(actorAccountId, visitId, request, ct);
    }

    private async Task<ClinicalMutationResult<ClinicalVisitDto>> CreateVisitCoreAsync(
        Guid actor, CreateClinicalVisitRequest req, CancellationToken ct)
    {
        if (req.VisitId == Guid.Empty)
            return await FailAsync<ClinicalVisitDto>(actor, "clinical.visit.create",
                "clinical_visit", req.VisitId.ToString(), "validation_failed", "invalid_visit_id", ct);
        var record = BuildDraftVisitRecord(actor, req);
        var inserted = await repository.TryInsertVisitAsync(record, ct);
        var outcome = inserted ? "accepted" : "duplicate_entry";
        await AuditAsync(actor, "clinical.visit.create", "clinical_visit", record.VisitId.ToString(), outcome, ct);
        return new(outcome, inserted ? ClinicalMappers.ToDto(record) : null);
    }

    private async Task<ClinicalMutationResult<ClinicalVisitDto>> UpdateVisitDraftCoreAsync(
        Guid actor, ClinicalVisitRecord existing, UpdateClinicalVisitDraftRequest req, CancellationToken ct)
    {
        if (existing.Status != ClinicalVisitStatus.Draft)
            return await FailAsync<ClinicalVisitDto>(actor, "clinical.visit.update",
                "clinical_visit", existing.VisitId.ToString(), "visit_already_finalized", null, ct);
        if (existing.RowVersion != req.ExpectedRowVersion || existing.RowVersion == long.MaxValue)
            return await FailAsync<ClinicalVisitDto>(actor, "clinical.visit.update",
                "clinical_visit", existing.VisitId.ToString(), "conflict", null, ct);
        return await PersistVisitUpdateAsync(actor, ApplyDraftUpdate(existing, req), req.ExpectedRowVersion, "clinical.visit.update", ct);
    }

    private async Task<ClinicalMutationResult<ClinicalVisitDto>> FinalizeVisitCoreAsync(
        Guid actor, ClinicalVisitRecord existing, long expectedVersion, CancellationToken ct)
    {
        if (existing.Status != ClinicalVisitStatus.Draft)
            return await FailAsync<ClinicalVisitDto>(actor, "clinical.visit.finalize",
                "clinical_visit", existing.VisitId.ToString(), "visit_already_finalized", null, ct);
        if (existing.RowVersion != expectedVersion || existing.RowVersion == long.MaxValue)
            return await FailAsync<ClinicalVisitDto>(actor, "clinical.visit.finalize",
                "clinical_visit", existing.VisitId.ToString(), "conflict", null, ct);
        var finalized = existing with { Status = ClinicalVisitStatus.Finalized, FinalizedUtc = clock.UtcNow, RowVersion = existing.RowVersion + 1 };
        return await PersistVisitUpdateAsync(actor, finalized, expectedVersion, "clinical.visit.finalize", ct);
    }

    private async Task<ClinicalMutationResult<ClinicalVisitDto>> PersistVisitUpdateAsync(
        Guid actor, ClinicalVisitRecord updated, long expectedVersion, string action, CancellationToken ct)
    {
        var saved = await repository.TryUpdateVisitAsync(updated, expectedVersion, ct);
        var outcome = saved ? "accepted" : "conflict";
        await AuditAsync(actor, action, "clinical_visit", updated.VisitId.ToString(), outcome, ct);
        return new(outcome, saved ? ClinicalMappers.ToDto(updated) : null);
    }

    private async Task<ClinicalMutationResult<ClinicalVisitDto>> AppendVisitAmendmentCoreAsync(
        Guid actor, Guid visitId, AppendVisitAmendmentRequest req, CancellationToken ct)
    {
        var original = await repository.FindVisitAsync(visitId, ct);
        if (original is null)
            return await FailAsync<ClinicalVisitDto>(actor, "clinical.visit.amend",
                "clinical_visit", visitId.ToString(), "not_found", null, ct);
        await RequirePatientAccessAsync(actor, original.PatientId, ct);
        if (original.Status != ClinicalVisitStatus.Finalized)
            return await FailAsync<ClinicalVisitDto>(actor, "clinical.visit.amend",
                "clinical_visit", visitId.ToString(), "visit_not_finalized", null, ct);
        return await InsertVisitAmendmentAsync(actor, original, req, ct);
    }

    private async Task<ClinicalMutationResult<ClinicalVisitDto>> InsertVisitAmendmentAsync(
        Guid actor, ClinicalVisitRecord original, AppendVisitAmendmentRequest req, CancellationToken ct)
    {
        var amendment = BuildAmendmentRecord(actor, original, req);
        var inserted = await repository.TryInsertVisitAsync(amendment, ct);
        var outcome = inserted ? "accepted" : "duplicate_entry";
        await AuditAsync(actor, "clinical.visit.amend", "clinical_visit", amendment.VisitId.ToString(), outcome, ct);
        return new(outcome, inserted ? ClinicalMappers.ToDto(amendment) : null);
    }

    private ClinicalVisitRecord BuildDraftVisitRecord(Guid actor, CreateClinicalVisitRequest req) => new(
        req.VisitId, req.PatientId, req.AppointmentId, ClinicalVisitStatus.Draft,
        ClinicalValidators.TrimEmpty(req.Diagnosis), ClinicalValidators.TrimEmpty(req.TreatmentSummary),
        ClinicalValidators.TrimEmpty(req.ClinicalNotes), ClinicalValidators.TrimOrNull(req.PaperProvenance),
        req.PaperRecordedDate, null, null, actor, clock.UtcNow, null, 1);

    private static ClinicalVisitRecord ApplyDraftUpdate(ClinicalVisitRecord existing, UpdateClinicalVisitDraftRequest req) =>
        existing with
        {
            Diagnosis = ClinicalValidators.TrimEmpty(req.Diagnosis),
            TreatmentSummary = ClinicalValidators.TrimEmpty(req.TreatmentSummary),
            ClinicalNotes = ClinicalValidators.TrimEmpty(req.ClinicalNotes),
            RowVersion = existing.RowVersion + 1
        };

    private ClinicalVisitRecord BuildAmendmentRecord(
        Guid actor, ClinicalVisitRecord original, AppendVisitAmendmentRequest req) => new(
        req.AmendmentId, original.PatientId, original.AppointmentId, ClinicalVisitStatus.Finalized,
        ClinicalValidators.TrimEmpty(req.Diagnosis), ClinicalValidators.TrimEmpty(req.TreatmentSummary),
        ClinicalValidators.TrimEmpty(req.ClinicalNotes), null, null, original.VisitId,
        ClinicalValidators.TrimEmpty(req.Reason), actor, clock.UtcNow, clock.UtcNow, 1);
}

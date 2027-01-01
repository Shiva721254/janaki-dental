using Janaki.Contracts;

namespace Janaki.Modules.Clinical;

internal sealed partial class ClinicalManagementService
{
    public async Task<IReadOnlyList<TreatmentPlanDto>> ListTreatmentPlansAsync(
        Guid actorAccountId, Guid patientId, CancellationToken ct)
    {
        await RequirePatientReadAsync(actorAccountId, patientId,
            "clinical.plan.read", "treatment_plan", ct);
        var rows = await repository.ListTreatmentPlansAsync(patientId, ct);
        await AuditAsync(actorAccountId, "clinical.plan.read", "treatment_plan", patientId.ToString(), "allowed", ct);
        return rows.Select(ClinicalMappers.ToDto).ToArray();
    }

    public async Task<ClinicalMutationResult<TreatmentPlanDto>> CreateTreatmentPlanAsync(
        Guid actorAccountId, CreateTreatmentPlanRequest request, CancellationToken ct)
    {
        await RequirePermissionAsync(actorAccountId, ClinicPermissions.ClinicalWrite,
            "clinical.plan.create", "treatment_plan", request.PlanId.ToString(), ct);
        if (!await PatientExistsAsync(actorAccountId, request.PatientId, ct))
            return await FailAsync<TreatmentPlanDto>(actorAccountId, "clinical.plan.create",
                "treatment_plan", request.PlanId.ToString(), "patient_not_found", null, ct);
        return await CreateTreatmentPlanCoreAsync(actorAccountId, request, ct);
    }

    public async Task<ClinicalMutationResult<TreatmentPlanDto>> UpdateTreatmentPlanStepAsync(
        Guid actorAccountId, Guid planId, Guid stepId, UpdateTreatmentPlanStepRequest request, CancellationToken ct)
    {
        await RequirePermissionAsync(actorAccountId, ClinicPermissions.ClinicalWrite,
            "clinical.plan.step.update", "treatment_plan", planId.ToString(), ct);
        if (!ClinicalValidators.IsValidStepStatus(request.Status))
            return await FailAsync<TreatmentPlanDto>(actorAccountId, "clinical.plan.step.update",
                "treatment_plan", planId.ToString(), "validation_failed", "invalid_step_status", ct);
        return await UpdateTreatmentPlanStepCoreAsync(actorAccountId, planId, stepId, request, ct);
    }

    public async Task<IReadOnlyList<ClinicalImageMetadataDto>> ListImagesAsync(
        Guid actorAccountId, Guid patientId, CancellationToken ct)
    {
        await RequirePatientReadAsync(actorAccountId, patientId,
            "clinical.image.read", "clinical_image", ct);
        var rows = await repository.ListImagesAsync(patientId, ct);
        await AuditAsync(actorAccountId, "clinical.image.read", "clinical_image", patientId.ToString(), "allowed", ct);
        return rows.Select(ClinicalMappers.ToDto).ToArray();
    }

    public async Task<ClinicalMutationResult<ClinicalImageMetadataDto>> RegisterImageAsync(
        Guid actorAccountId, RegisterClinicalImageRequest request, CancellationToken ct)
    {
        await RequirePermissionAsync(actorAccountId, ClinicPermissions.ClinicalWrite,
            "clinical.image.register", "clinical_image", request.ImageId.ToString(), ct);
        if (!await PatientExistsAsync(actorAccountId, request.PatientId, ct))
            return await FailAsync<ClinicalImageMetadataDto>(actorAccountId, "clinical.image.register",
                "clinical_image", request.ImageId.ToString(), "patient_not_found", null, ct);
        return await RegisterImageCoreAsync(actorAccountId, request, ct);
    }

    public async Task<ClinicalMutationResult<ClinicalImageMetadataDto>> CorrectImageLinkAsync(
        Guid actorAccountId, Guid imageId, CorrectClinicalImageLinkRequest request, CancellationToken ct)
    {
        await RequirePermissionAsync(actorAccountId, ClinicPermissions.ClinicalWrite,
            "clinical.image.correct_link", "clinical_image", imageId.ToString(), ct);
        if (string.IsNullOrWhiteSpace(request.Reason))
            return await FailAsync<ClinicalImageMetadataDto>(actorAccountId, "clinical.image.correct_link",
                "clinical_image", imageId.ToString(), "validation_failed", "correction_reason_required", ct);
        return await CorrectImageLinkCoreAsync(actorAccountId, imageId, request, ct);
    }

    private async Task<ClinicalMutationResult<TreatmentPlanDto>> CreateTreatmentPlanCoreAsync(
        Guid actor, CreateTreatmentPlanRequest req, CancellationToken ct)
    {
        var error = ClinicalValidators.ValidateTreatmentPlan(req);
        if (error is not null)
            return await FailAsync<TreatmentPlanDto>(actor, "clinical.plan.create",
                "treatment_plan", req.PlanId.ToString(), "validation_failed", error, ct);
        var plan = BuildTreatmentPlanRecord(actor, req);
        var inserted = await repository.TryInsertTreatmentPlanAsync(plan, ct);
        var outcome = inserted ? "accepted" : "duplicate_entry";
        await AuditAsync(actor, "clinical.plan.create", "treatment_plan", plan.PlanId.ToString(), outcome, ct);
        return new(outcome, inserted ? ClinicalMappers.ToDto(plan) : null);
    }

    private async Task<ClinicalMutationResult<TreatmentPlanDto>> UpdateTreatmentPlanStepCoreAsync(
        Guid actor, Guid planId, Guid stepId, UpdateTreatmentPlanStepRequest req, CancellationToken ct)
    {
        var plan = await repository.FindTreatmentPlanAsync(planId, ct);
        if (plan is null || plan.Steps.All(s => s.StepId != stepId))
            return await FailAsync<TreatmentPlanDto>(actor, "clinical.plan.step.update",
                "treatment_plan", planId.ToString(), "not_found", null, ct);
        await RequirePatientAccessAsync(actor, plan.PatientId, ct);
        if (plan.RowVersion == long.MaxValue)
            return await FailAsync<TreatmentPlanDto>(actor, "clinical.plan.step.update",
                "treatment_plan", planId.ToString(), "conflict", null, ct);
        return await PersistPlanStepUpdateAsync(actor, plan, stepId, req, ct);
    }

    private async Task<ClinicalMutationResult<TreatmentPlanDto>> PersistPlanStepUpdateAsync(
        Guid actor, TreatmentPlanRecord plan, Guid stepId, UpdateTreatmentPlanStepRequest req, CancellationToken ct)
    {
        var updatedSteps = ReplaceStep(plan.Steps, stepId, req);
        var updatedPlan = plan with { Steps = updatedSteps, RowVersion = plan.RowVersion + 1 };
        var saved = await repository.TryUpdateTreatmentPlanAsync(updatedPlan, plan.RowVersion, ct);
        var outcome = saved ? "accepted" : "conflict";
        await AuditAsync(actor, "clinical.plan.step.update", "treatment_plan", plan.PlanId.ToString(), outcome, ct);
        return new(outcome, saved ? ClinicalMappers.ToDto(updatedPlan) : null);
    }

    private TreatmentPlanRecord BuildTreatmentPlanRecord(Guid actor, CreateTreatmentPlanRequest req)
    {
        var now = clock.UtcNow;
        var steps = req.Steps
            .OrderBy(s => s.SequenceOrder)
            .Select(s => new TreatmentPlanStepRecord(s.StepId, s.SequenceOrder, s.TreatmentId, s.FdiToothNumber,
                ClinicalValidators.TrimEmpty(s.Description), s.EstimatedFeeNpr,
                TreatmentPlanStepStatus.Planned, null, now))
            .ToArray();
        return new(req.PlanId, req.PatientId, ClinicalValidators.TrimEmpty(req.Title), steps, actor, now, 1);
    }

    private TreatmentPlanStepRecord[] ReplaceStep(
        IReadOnlyList<TreatmentPlanStepRecord> steps, Guid stepId, UpdateTreatmentPlanStepRequest req)
    {
        var status = ClinicalValidators.TrimEmpty(req.Status);
        var notes = ClinicalValidators.TrimOrNull(req.Notes);
        return steps.Select(s => s.StepId != stepId ? s : s with
        {
            Status = status,
            Notes = notes,
            UpdatedUtc = clock.UtcNow
        }).ToArray();
    }

    private async Task<ClinicalMutationResult<ClinicalImageMetadataDto>> RegisterImageCoreAsync(
        Guid actor, RegisterClinicalImageRequest req, CancellationToken ct)
    {
        var error = ClinicalValidators.ValidateImage(req);
        if (error is not null)
            return await FailAsync<ClinicalImageMetadataDto>(actor, "clinical.image.register",
                "clinical_image", req.ImageId.ToString(), "validation_failed", error, ct);
        if (!await VisitBelongsToPatientAsync(req.VisitId, req.PatientId, ct))
            return await FailAsync<ClinicalImageMetadataDto>(actor, "clinical.image.register",
                "clinical_image", req.ImageId.ToString(), "validation_failed", "visit_patient_mismatch", ct);
        return await VerifyAndInsertImageAsync(actor, req, ct);
    }

    private async Task<ClinicalMutationResult<ClinicalImageMetadataDto>> VerifyAndInsertImageAsync(
        Guid actor, RegisterClinicalImageRequest req, CancellationToken ct)
    {
        var key = ClinicalValidators.TrimEmpty(req.SyntheticStorageKey);
        var sha = ClinicalValidators.TrimEmpty(req.Sha256Hex).ToLowerInvariant();
        if (!await imageStorage.VerifySyntheticObjectIntegrityAsync(key, sha, ct))
            return await FailAsync<ClinicalImageMetadataDto>(actor, "clinical.image.register",
                "clinical_image", req.ImageId.ToString(), "integrity_check_failed", null, ct);
        return await InsertImageAsync(actor, BuildImageRecord(actor, req, key, sha), ct);
    }

    private async Task<ClinicalMutationResult<ClinicalImageMetadataDto>> InsertImageAsync(
        Guid actor, ClinicalImageMetadataRecord record, CancellationToken ct)
    {
        var inserted = await repository.TryInsertImageAsync(record, ct);
        var outcome = inserted ? "accepted" : "duplicate_entry";
        await AuditAsync(actor, "clinical.image.register", "clinical_image", record.ImageId.ToString(), outcome, ct);
        return new(outcome, inserted ? ClinicalMappers.ToDto(record) : null);
    }

    private async Task<ClinicalMutationResult<ClinicalImageMetadataDto>> CorrectImageLinkCoreAsync(
        Guid actor, Guid imageId, CorrectClinicalImageLinkRequest req, CancellationToken ct)
    {
        var existing = await repository.FindImageAsync(imageId, ct);
        if (existing is null)
            return await FailAsync<ClinicalImageMetadataDto>(actor, "clinical.image.correct_link",
                "clinical_image", imageId.ToString(), "not_found", null, ct);
        await RequirePatientAccessAsync(actor, existing.PatientId, ct);
        if (!await VisitBelongsToPatientAsync(req.NewVisitId, existing.PatientId, ct))
            return await FailAsync<ClinicalImageMetadataDto>(actor, "clinical.image.correct_link",
                "clinical_image", imageId.ToString(), "validation_failed", "visit_patient_mismatch", ct);
        return await PersistImageLinkCorrectionAsync(actor, existing, req, ct);
    }

    private async Task<ClinicalMutationResult<ClinicalImageMetadataDto>> PersistImageLinkCorrectionAsync(
        Guid actor, ClinicalImageMetadataRecord existing, CorrectClinicalImageLinkRequest req, CancellationToken ct)
    {
        var reason = ClinicalValidators.TrimEmpty(req.Reason);
        var updated = await repository.TryUpdateImageLinkAsync(existing.ImageId, req.NewVisitId, reason, ct);
        var outcome = updated ? "accepted" : "not_found";
        await AuditAsync(actor, "clinical.image.correct_link", "clinical_image", existing.ImageId.ToString(), outcome, ct);
        var dto = updated ? ClinicalMappers.ToDto(existing with { VisitId = req.NewVisitId, LinkCorrectionReason = reason }) : null;
        return new(outcome, dto);
    }

    private async Task<bool> VisitBelongsToPatientAsync(Guid? visitId, Guid patientId, CancellationToken ct)
    {
        if (!visitId.HasValue) return true;
        var visit = await repository.FindVisitAsync(visitId.Value, ct);
        return visit is not null && visit.PatientId == patientId;
    }

    private ClinicalImageMetadataRecord BuildImageRecord(
        Guid actor, RegisterClinicalImageRequest req, string key, string sha) => new(
        req.ImageId, req.PatientId, req.VisitId, ClinicalValidators.TrimEmpty(req.Modality),
        ClinicalValidators.TrimEmpty(req.ContentType), req.ByteLength, sha,
        req.IsForPresentation, key, null, actor, clock.UtcNow);
}

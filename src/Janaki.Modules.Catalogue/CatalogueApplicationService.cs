using Janaki.Contracts;
using Janaki.Modules.Catalogue.Domain;

namespace Janaki.Modules.Catalogue;

internal sealed class CatalogueApplicationService(
    ITreatmentCatalogueStore store,
    ITreatmentValidator validator,
    IClinicTransactionScope transactionScope,
    IStaffAccountManagementPort accountPort,
    IAuthorizationPort authorizationPort,
    IActivityAuditPort auditPort,
    IClinicClock clock) : ITreatmentCatalogueApplicationPort, ITreatmentCataloguePort
{
    public async Task<TreatmentSummaryDto?> FindAsync(
        Guid actorAccountId,
        Guid treatmentId,
        CancellationToken cancellationToken)
    {
        await AuthorizeActorAsync(actorAccountId, ClinicPermissions.CatalogueRead, "catalogue.treatment.read", treatmentId.ToString("D"), cancellationToken);
        var record = await store.FindByIdAsync(treatmentId, cancellationToken);
        return record is null ? null : MapSummary(record);
    }

    public async Task<TreatmentSummaryDto?> FindForBookingAsync(Guid actorAccountId, Guid treatmentId, CancellationToken ct)
    {
        await AuthorizeActorAsync(actorAccountId, ClinicPermissions.CatalogueRead, "catalogue.treatment.read", treatmentId.ToString("D"), ct);
        var record = await store.FindForBookingAsync(treatmentId, ct);
        return record is null ? null : MapSummary(record);
    }

    public async Task<IReadOnlyList<TreatmentDetailDto>> ListAsync(
        Guid actorAccountId,
        bool includeInactive,
        CancellationToken cancellationToken)
    {
        await AuthorizeActorAsync(actorAccountId, ClinicPermissions.CatalogueRead, "catalogue.treatment.list", "list", cancellationToken);
        var records = await store.ListAsync(includeInactive, cancellationToken);
        return records.Select(MapDetail).ToArray();
    }

    public async Task<TreatmentDetailDto?> GetByIdAsync(
        Guid actorAccountId,
        Guid treatmentId,
        CancellationToken cancellationToken)
    {
        await AuthorizeActorAsync(actorAccountId, ClinicPermissions.CatalogueRead, "catalogue.treatment.read", treatmentId.ToString("D"), cancellationToken);
        var record = await store.FindByIdAsync(treatmentId, cancellationToken);
        return record is null ? null : MapDetail(record);
    }

    public async Task<CatalogueOperationResult<TreatmentDetailDto>> CreateAsync(
        Guid actorAccountId,
        CreateTreatmentRequest request,
        CancellationToken cancellationToken)
    {
        await AuthorizeActorAsync(actorAccountId, ClinicPermissions.CatalogueWrite, "catalogue.treatment.create", "new", cancellationToken);
        var spec = validator.ValidateSpecification(request.Code, request.Name, request.DefaultDurationMinutes, request.DefaultFeeNpr);
        if (!spec.IsSuccess) return MapDomainError(spec.Error!);
        var created = Treatment.Create(Guid.NewGuid(), spec.Value!.Code, spec.Value.Name, spec.Value.DefaultDuration, spec.Value.DefaultFeeNpr, clock.UtcNow);
        if (!created.IsSuccess) return MapDomainError(created.Error!);
        return await PersistCreateAsync(actorAccountId, created.Value!, cancellationToken);
    }

    public async Task<CatalogueOperationResult<TreatmentDetailDto>> UpdateAsync(
        Guid actorAccountId,
        Guid treatmentId,
        UpdateTreatmentRequest request,
        CancellationToken cancellationToken)
    {
        await AuthorizeActorAsync(actorAccountId, ClinicPermissions.CatalogueWrite, "catalogue.treatment.update", treatmentId.ToString("D"), cancellationToken);
        var validated = validator.ValidateUpdate(request.Name, request.DefaultDurationMinutes, request.DefaultFeeNpr);
        if (!validated.IsSuccess) return MapDomainError(validated.Error!);
        return await MutateAsync(
            actorAccountId, treatmentId, request.ExpectedRowVersion, "catalogue.treatment.update",
            t => t.UpdateDetails(validated.Value!.Name, validated.Value.DefaultDuration, validated.Value.DefaultFeeNpr, request.ExpectedRowVersion, clock.UtcNow),
            cancellationToken);
    }

    public async Task<CatalogueOperationResult<TreatmentDetailDto>> DeactivateAsync(
        Guid actorAccountId,
        Guid treatmentId,
        long expectedRowVersion,
        CancellationToken cancellationToken)
    {
        await AuthorizeActorAsync(actorAccountId, ClinicPermissions.CatalogueWrite, "catalogue.treatment.deactivate", treatmentId.ToString("D"), cancellationToken);
        return await MutateAsync(
            actorAccountId, treatmentId, expectedRowVersion, "catalogue.treatment.deactivate",
            t => t.Deactivate(expectedRowVersion, clock.UtcNow),
            cancellationToken);
    }

    public async Task<CatalogueOperationResult<TreatmentDetailDto>> ReactivateAsync(
        Guid actorAccountId,
        Guid treatmentId,
        long expectedRowVersion,
        CancellationToken cancellationToken)
    {
        await AuthorizeActorAsync(actorAccountId, ClinicPermissions.CatalogueWrite, "catalogue.treatment.reactivate", treatmentId.ToString("D"), cancellationToken);
        return await MutateAsync(
            actorAccountId, treatmentId, expectedRowVersion, "catalogue.treatment.reactivate",
            t => t.Reactivate(expectedRowVersion, clock.UtcNow),
            cancellationToken);
    }

    private async Task AuthorizeActorAsync(
        Guid actorAccountId,
        string requiredPermission,
        string action,
        string resourceId,
        CancellationToken cancellationToken)
    {
        var actor = actorAccountId == Guid.Empty
            ? null
            : await accountPort.GetAccountSummaryAsync(actorAccountId, cancellationToken);
        if (actor is not null && actor.IsActive && authorizationPort.HasPermission(actor.Roles, requiredPermission))
            return;
        Guid? auditActor = actorAccountId == Guid.Empty ? null : actorAccountId;
        await auditPort.RecordAsync(auditActor, action, "catalogue.treatment", resourceId, "denied", cancellationToken);
        throw new UnauthorizedAccessException("Actor is not authorized for this catalogue operation.");
    }

    private Task<CatalogueOperationResult<TreatmentDetailDto>> PersistCreateAsync(
        Guid actorAccountId,
        Treatment treatment,
        CancellationToken cancellationToken) =>
        transactionScope.ExecuteAsync(
            ct => ExecuteInsertWithAuditAsync(actorAccountId, treatment, ct),
            cancellationToken);

    private async Task<CatalogueOperationResult<TreatmentDetailDto>> ExecuteInsertWithAuditAsync(
        Guid actorAccountId,
        Treatment treatment,
        CancellationToken ct)
    {
        var record = MapRecord(treatment);
        var outcome = await store.TryInsertAsync(record, ct);
        if (outcome == TreatmentWriteOutcome.DuplicateCode)
            return ConflictResult("duplicate_code", "A treatment with the specified code already exists.");
        await RecordAuditAsync(actorAccountId, "catalogue.treatment.create", treatment.TreatmentId, ct);
        return CatalogueOperationResult.Created(MapDetail(record));
    }

    private Task<CatalogueOperationResult<TreatmentDetailDto>> MutateAsync(
        Guid actorAccountId,
        Guid treatmentId,
        long expectedRowVersion,
        string auditAction,
        Func<Treatment, CatalogueDomainResult<Treatment>> mutate,
        CancellationToken cancellationToken) =>
        transactionScope.ExecuteAsync(
            ct => ExecuteMutationWithAuditAsync(actorAccountId, treatmentId, expectedRowVersion, auditAction, mutate, ct),
            cancellationToken);

    private async Task<CatalogueOperationResult<TreatmentDetailDto>> ExecuteMutationWithAuditAsync(
        Guid actorAccountId,
        Guid treatmentId,
        long expectedRowVersion,
        string auditAction,
        Func<Treatment, CatalogueDomainResult<Treatment>> mutate,
        CancellationToken ct)
    {
        var existingRecord = await store.FindByIdAsync(treatmentId, ct);
        if (existingRecord is null) return NotFoundResult();
        var rehydrated = RehydrateFromRecord(existingRecord);
        if (!rehydrated.IsSuccess) return MapDomainError(rehydrated.Error!);
        var mutated = mutate(rehydrated.Value!);
        if (!mutated.IsSuccess) return MapDomainError(mutated.Error!);
        return await PersistCasUpdateAsync(actorAccountId, mutated.Value!, expectedRowVersion, auditAction, ct);
    }

    private async Task<CatalogueOperationResult<TreatmentDetailDto>> PersistCasUpdateAsync(
        Guid actorAccountId,
        Treatment mutated,
        long expectedRowVersion,
        string auditAction,
        CancellationToken ct)
    {
        var record = MapRecord(mutated);
        var outcome = await store.TryUpdateCompareAndSwapAsync(record, expectedRowVersion, ct);
        if (outcome == TreatmentWriteOutcome.NotFound) return NotFoundResult();
        if (outcome == TreatmentWriteOutcome.ConcurrencyConflict)
            return ConflictResult("concurrency_conflict", "Treatment was modified concurrently; refresh and retry.");
        await RecordAuditAsync(actorAccountId, auditAction, mutated.TreatmentId, ct);
        return CatalogueOperationResult.Ok(MapDetail(record));
    }

    private static CatalogueDomainResult<Treatment> RehydrateFromRecord(TreatmentRecord record)
    {
        var code = TreatmentCode.Create(record.Code);
        var name = TreatmentName.Create(record.Name);
        var duration = TreatmentDuration.Create(record.DefaultDurationMinutes);
        var fee = NprMoney.Create(record.DefaultFeeNpr);
        if (!code.IsSuccess) return CatalogueDomainResult.Failure<Treatment>(code.Error!);
        if (!name.IsSuccess) return CatalogueDomainResult.Failure<Treatment>(name.Error!);
        if (!duration.IsSuccess) return CatalogueDomainResult.Failure<Treatment>(duration.Error!);
        if (!fee.IsSuccess) return CatalogueDomainResult.Failure<Treatment>(fee.Error!);
        return Treatment.Rehydrate(record.TreatmentId, code.Value!, name.Value!, duration.Value, fee.Value, record.IsActive, record.RowVersion);
    }

    private Task RecordAuditAsync(Guid actorAccountId, string action, Guid treatmentId, CancellationToken ct) =>
        auditPort.RecordAsync(
            actorAccountId, action, "catalogue.treatment", treatmentId.ToString("D"), "success", ct);

    private static CatalogueOperationResult<TreatmentDetailDto> MapDomainError(CatalogueDomainError error) =>
        error.Code switch
        {
            CatalogueErrorCode.NotFound => NotFoundResult(),
            CatalogueErrorCode.ConcurrencyConflict => ConflictResult("concurrency_conflict", error.Message),
            CatalogueErrorCode.DuplicateCode => ConflictResult("duplicate_code", error.Message),
            CatalogueErrorCode.AlreadyActive => ConflictResult("already_active", error.Message),
            CatalogueErrorCode.AlreadyInactive => ConflictResult("already_inactive", error.Message),
            CatalogueErrorCode.RowVersionOverflow => ConflictResult("row_version_overflow", error.Message),
            _ => CatalogueOperationResult.Failure<TreatmentDetailDto>(CatalogueOperationStatus.ValidationFailed, "validation_failed", error.Message)
        };

    private static CatalogueOperationResult<TreatmentDetailDto> NotFoundResult() =>
        CatalogueOperationResult.Failure<TreatmentDetailDto>(CatalogueOperationStatus.NotFound, "not_found", "Treatment was not found.");

    private static CatalogueOperationResult<TreatmentDetailDto> ConflictResult(string code, string message) =>
        CatalogueOperationResult.Failure<TreatmentDetailDto>(CatalogueOperationStatus.Conflict, code, message);

    private static TreatmentRecord MapRecord(Treatment t) =>
        new(t.TreatmentId, t.Code.Value, t.Name.Value, t.DefaultDuration.Minutes, t.DefaultFeeNpr.Amount, t.IsActive, t.RowVersion);

    private static TreatmentDetailDto MapDetail(TreatmentRecord r) =>
        new(r.TreatmentId, r.Code, r.Name, r.DefaultDurationMinutes, r.DefaultFeeNpr, r.IsActive, r.RowVersion);

    private static TreatmentSummaryDto MapSummary(TreatmentRecord r) =>
        new(r.TreatmentId, r.Code, r.Name, r.DefaultDurationMinutes, r.DefaultFeeNpr, r.IsActive);
}

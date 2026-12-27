using Janaki.Contracts;

namespace Janaki.Modules.Catalogue.Domain;

public sealed class TreatmentValidator : ITreatmentValidator
{
    public CatalogueDomainResult<ValidatedTreatmentSpec> ValidateSpecification(
        string? code,
        string? name,
        int durationMinutes,
        decimal feeNpr)
    {
        var codeResult = TreatmentCode.Create(code);
        if (!codeResult.IsSuccess)
        {
            return CatalogueDomainResult.Failure<ValidatedTreatmentSpec>(codeResult.Error!);
        }

        var updateResult = ValidateUpdate(name, durationMinutes, feeNpr);
        if (!updateResult.IsSuccess)
        {
            return CatalogueDomainResult.Failure<ValidatedTreatmentSpec>(updateResult.Error!);
        }

        return BuildSpec(codeResult.Value!, updateResult.Value!);
    }

    public CatalogueDomainResult<ValidatedTreatmentUpdate> ValidateUpdate(
        string? name,
        int durationMinutes,
        decimal feeNpr)
    {
        var nameResult = TreatmentName.Create(name);
        if (!nameResult.IsSuccess)
        {
            return CatalogueDomainResult.Failure<ValidatedTreatmentUpdate>(nameResult.Error!);
        }

        var durationResult = TreatmentDuration.Create(durationMinutes);
        if (!durationResult.IsSuccess)
        {
            return CatalogueDomainResult.Failure<ValidatedTreatmentUpdate>(durationResult.Error!);
        }

        return CompleteUpdateValidation(nameResult.Value!, durationResult.Value, feeNpr);
    }

    private static CatalogueDomainResult<ValidatedTreatmentSpec> BuildSpec(
        TreatmentCode code,
        ValidatedTreatmentUpdate update) =>
        CatalogueDomainResult.Success(
            new ValidatedTreatmentSpec(code, update.Name, update.DefaultDuration, update.DefaultFeeNpr));

    private static CatalogueDomainResult<ValidatedTreatmentUpdate> CompleteUpdateValidation(
        TreatmentName name,
        TreatmentDuration duration,
        decimal feeNpr)
    {
        var feeResult = NprMoney.Create(feeNpr);
        if (!feeResult.IsSuccess)
        {
            return CatalogueDomainResult.Failure<ValidatedTreatmentUpdate>(feeResult.Error!);
        }

        return CatalogueDomainResult.Success(
            new ValidatedTreatmentUpdate(name, duration, feeResult.Value));
    }
}

internal sealed class TreatmentCatalogueDomainService(
    ITreatmentRepository repository,
    ITreatmentValidator validator,
    IClinicClock clock) : ITreatmentCatalogueDomainService
{
    public async Task<CatalogueDomainResult<Treatment>> CreateTreatmentAsync(
        CreateTreatmentCommand command,
        CancellationToken cancellationToken)
    {
        var specResult = validator.ValidateSpecification(
            command.Code, command.Name, command.DefaultDurationMinutes, command.DefaultFeeNpr);
        if (!specResult.IsSuccess)
        {
            return CatalogueDomainResult.Failure<Treatment>(specResult.Error!);
        }

        if (await repository.ExistsByCodeAsync(specResult.Value!.Code, cancellationToken))
        {
            return DuplicateCodeResult();
        }

        return await CreateAndPersistAsync(command.TreatmentId, specResult.Value, cancellationToken);
    }

    public async Task<CatalogueDomainResult<Treatment>> UpdateTreatmentAsync(
        UpdateTreatmentCommand command,
        CancellationToken cancellationToken)
    {
        var updateResult = validator.ValidateUpdate(
            command.Name, command.DefaultDurationMinutes, command.DefaultFeeNpr);
        if (!updateResult.IsSuccess)
        {
            return CatalogueDomainResult.Failure<Treatment>(updateResult.Error!);
        }

        var existing = await repository.GetByIdAsync(command.TreatmentId, cancellationToken);
        if (existing is null)
        {
            return NotFoundResult();
        }

        return await ApplyUpdateAsync(existing, updateResult.Value!, command.ExpectedRowVersion, cancellationToken);
    }

    public async Task<CatalogueDomainResult<Treatment>> DeactivateTreatmentAsync(
        Guid treatmentId,
        long expectedRowVersion,
        CancellationToken cancellationToken)
    {
        var existing = await repository.GetByIdAsync(treatmentId, cancellationToken);
        if (existing is null)
        {
            return NotFoundResult();
        }

        var deactivated = existing.Deactivate(expectedRowVersion, clock.UtcNow);
        return await PersistIfSuccessAsync(deactivated, cancellationToken);
    }

    public async Task<CatalogueDomainResult<Treatment>> ReactivateTreatmentAsync(
        Guid treatmentId,
        long expectedRowVersion,
        CancellationToken cancellationToken)
    {
        var existing = await repository.GetByIdAsync(treatmentId, cancellationToken);
        if (existing is null)
        {
            return NotFoundResult();
        }

        var reactivated = existing.Reactivate(expectedRowVersion, clock.UtcNow);
        return await PersistIfSuccessAsync(reactivated, cancellationToken);
    }

    public async Task<IReadOnlyList<TreatmentBookingSnapshot>> ListBookableTreatmentsAsync(
        CancellationToken cancellationToken)
    {
        var activeTreatments = await repository.ListAsync(includeInactive: false, cancellationToken);
        return activeTreatments
            .Where(t => t.IsActive)
            .Select(t => t.ToBookingSnapshot())
            .ToArray();
    }

    public async Task<TreatmentBookingSnapshot?> GetTreatmentForHistoricalReferenceAsync(
        Guid treatmentId,
        CancellationToken cancellationToken)
    {
        var existing = await repository.GetByIdAsync(treatmentId, cancellationToken);
        return existing?.ToBookingSnapshot();
    }

    public async Task<CatalogueDomainResult<TreatmentBookingSnapshot>> ResolveBookableTreatmentAsync(
        Guid treatmentId,
        CancellationToken cancellationToken)
    {
        var existing = await repository.GetByIdAsync(treatmentId, cancellationToken);
        if (existing is null)
        {
            return CatalogueDomainResult.Failure<TreatmentBookingSnapshot>(
                CatalogueErrorCode.NotFound,
                "Treatment was not found.");
        }

        return existing.EnsureBookable();
    }

    private async Task<CatalogueDomainResult<Treatment>> CreateAndPersistAsync(
        Guid treatmentId,
        ValidatedTreatmentSpec spec,
        CancellationToken cancellationToken)
    {
        var created = Treatment.Create(
            treatmentId, spec.Code, spec.Name, spec.DefaultDuration, spec.DefaultFeeNpr, clock.UtcNow);
        return await PersistIfSuccessAsync(created, cancellationToken);
    }

    private async Task<CatalogueDomainResult<Treatment>> ApplyUpdateAsync(
        Treatment existing,
        ValidatedTreatmentUpdate update,
        long expectedRowVersion,
        CancellationToken cancellationToken)
    {
        var mutated = existing.UpdateDetails(
            update.Name, update.DefaultDuration, update.DefaultFeeNpr, expectedRowVersion, clock.UtcNow);
        return await PersistIfSuccessAsync(mutated, cancellationToken);
    }

    private async Task<CatalogueDomainResult<Treatment>> PersistIfSuccessAsync(
        CatalogueDomainResult<Treatment> result,
        CancellationToken cancellationToken)
    {
        if (result.IsSuccess)
        {
            await repository.SaveAsync(result.Value!, cancellationToken);
        }

        return result;
    }

    private static CatalogueDomainResult<Treatment> DuplicateCodeResult() =>
        CatalogueDomainResult.Failure<Treatment>(
            CatalogueErrorCode.DuplicateCode,
            "A treatment with the specified code already exists.");

    private static CatalogueDomainResult<Treatment> NotFoundResult() =>
        CatalogueDomainResult.Failure<Treatment>(
            CatalogueErrorCode.NotFound,
            "Treatment was not found.");
}

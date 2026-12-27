using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Janaki.Unit.Tests")]

namespace Janaki.Modules.Catalogue.Domain;

public sealed record CreateTreatmentCommand(
    Guid TreatmentId,
    string Code,
    string Name,
    int DefaultDurationMinutes,
    decimal DefaultFeeNpr);

public sealed record UpdateTreatmentCommand(
    Guid TreatmentId,
    string Name,
    int DefaultDurationMinutes,
    decimal DefaultFeeNpr,
    long ExpectedRowVersion);

public sealed record ValidatedTreatmentSpec(
    TreatmentCode Code,
    TreatmentName Name,
    TreatmentDuration DefaultDuration,
    NprMoney DefaultFeeNpr);

public sealed record ValidatedTreatmentUpdate(
    TreatmentName Name,
    TreatmentDuration DefaultDuration,
    NprMoney DefaultFeeNpr);

public interface ITreatmentValidator
{
    CatalogueDomainResult<ValidatedTreatmentSpec> ValidateSpecification(
        string? code,
        string? name,
        int durationMinutes,
        decimal feeNpr);

    CatalogueDomainResult<ValidatedTreatmentUpdate> ValidateUpdate(
        string? name,
        int durationMinutes,
        decimal feeNpr);
}

internal interface ITreatmentRepository
{
    Task<Treatment?> GetByIdAsync(Guid treatmentId, CancellationToken cancellationToken);

    Task<Treatment?> GetByCodeAsync(TreatmentCode code, CancellationToken cancellationToken);

    Task<IReadOnlyList<Treatment>> ListAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<bool> ExistsByCodeAsync(TreatmentCode code, CancellationToken cancellationToken);

    Task SaveAsync(Treatment treatment, CancellationToken cancellationToken);
}

internal interface ITreatmentCatalogueDomainService
{
    Task<CatalogueDomainResult<Treatment>> CreateTreatmentAsync(
        CreateTreatmentCommand command,
        CancellationToken cancellationToken);

    Task<CatalogueDomainResult<Treatment>> UpdateTreatmentAsync(
        UpdateTreatmentCommand command,
        CancellationToken cancellationToken);

    Task<CatalogueDomainResult<Treatment>> DeactivateTreatmentAsync(
        Guid treatmentId,
        long expectedRowVersion,
        CancellationToken cancellationToken);

    Task<CatalogueDomainResult<Treatment>> ReactivateTreatmentAsync(
        Guid treatmentId,
        long expectedRowVersion,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<TreatmentBookingSnapshot>> ListBookableTreatmentsAsync(
        CancellationToken cancellationToken);

    Task<TreatmentBookingSnapshot?> GetTreatmentForHistoricalReferenceAsync(
        Guid treatmentId,
        CancellationToken cancellationToken);

    Task<CatalogueDomainResult<TreatmentBookingSnapshot>> ResolveBookableTreatmentAsync(
        Guid treatmentId,
        CancellationToken cancellationToken);
}

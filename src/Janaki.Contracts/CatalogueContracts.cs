namespace Janaki.Contracts;

public enum TreatmentWriteOutcome
{
    Applied = 1,
    DuplicateCode = 2,
    ConcurrencyConflict = 3,
    NotFound = 4
}

public sealed record TreatmentRecord(
    Guid TreatmentId,
    string Code,
    string Name,
    int DefaultDurationMinutes,
    decimal DefaultFeeNpr,
    bool IsActive,
    long RowVersion);

public interface ITreatmentCatalogueStore
{
    Task<TreatmentRecord?> FindByIdAsync(Guid treatmentId, CancellationToken cancellationToken);
    Task<TreatmentRecord?> FindForBookingAsync(Guid treatmentId, CancellationToken cancellationToken);

    Task<TreatmentRecord?> FindByCodeAsync(string normalizedCode, CancellationToken cancellationToken);

    Task<IReadOnlyList<TreatmentRecord>> ListAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<TreatmentWriteOutcome> TryInsertAsync(TreatmentRecord record, CancellationToken cancellationToken);

    Task<TreatmentWriteOutcome> TryUpdateCompareAndSwapAsync(
        TreatmentRecord updated,
        long expectedRowVersion,
        CancellationToken cancellationToken);
}

public sealed record TreatmentDetailDto(
    Guid TreatmentId,
    string Code,
    string Name,
    int DefaultDurationMinutes,
    decimal DefaultFeeNpr,
    bool IsActive,
    long RowVersion);

public sealed record CreateTreatmentRequest(
    string Code,
    string Name,
    int DefaultDurationMinutes,
    decimal DefaultFeeNpr);

public sealed record UpdateTreatmentRequest(
    string Name,
    int DefaultDurationMinutes,
    decimal DefaultFeeNpr,
    long ExpectedRowVersion);

public sealed record TreatmentLifecycleRequest(long ExpectedRowVersion);

public enum CatalogueOperationStatus
{
    Ok = 1,
    Created = 2,
    ValidationFailed = 3,
    NotFound = 4,
    Conflict = 5
}

public sealed record CatalogueOperationError(string Code, string Message);

public sealed record CatalogueOperationResult<T>(
    CatalogueOperationStatus Status,
    T? Value,
    CatalogueOperationError? Error);

public static class CatalogueOperationResult
{
    public static CatalogueOperationResult<T> Ok<T>(T value) =>
        new(CatalogueOperationStatus.Ok, value, null);

    public static CatalogueOperationResult<T> Created<T>(T value) =>
        new(CatalogueOperationStatus.Created, value, null);

    public static CatalogueOperationResult<T> Failure<T>(
        CatalogueOperationStatus status,
        string code,
        string message) =>
        new(status, default, new CatalogueOperationError(code, message));
}

public interface ITreatmentCatalogueApplicationPort
{
    Task<IReadOnlyList<TreatmentDetailDto>> ListAsync(
        Guid actorAccountId,
        bool includeInactive,
        CancellationToken cancellationToken);

    Task<TreatmentDetailDto?> GetByIdAsync(
        Guid actorAccountId,
        Guid treatmentId,
        CancellationToken cancellationToken);

    Task<CatalogueOperationResult<TreatmentDetailDto>> CreateAsync(
        Guid actorAccountId,
        CreateTreatmentRequest request,
        CancellationToken cancellationToken);

    Task<CatalogueOperationResult<TreatmentDetailDto>> UpdateAsync(
        Guid actorAccountId,
        Guid treatmentId,
        UpdateTreatmentRequest request,
        CancellationToken cancellationToken);

    Task<CatalogueOperationResult<TreatmentDetailDto>> DeactivateAsync(
        Guid actorAccountId,
        Guid treatmentId,
        long expectedRowVersion,
        CancellationToken cancellationToken);

    Task<CatalogueOperationResult<TreatmentDetailDto>> ReactivateAsync(
        Guid actorAccountId,
        Guid treatmentId,
        long expectedRowVersion,
        CancellationToken cancellationToken);
}

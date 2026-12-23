namespace Janaki.Modules.Catalogue.Domain;

public enum CatalogueErrorCode
{
    InvalidTreatmentId = 1,
    InvalidCode = 2,
    InvalidName = 3,
    InvalidDuration = 4,
    InvalidFeeAmount = 5,
    InvalidFeePrecision = 6,
    InvalidRowVersion = 7,
    InvalidTimestamp = 8,
    DuplicateCode = 9,
    AlreadyActive = 10,
    AlreadyInactive = 11,
    InactiveTreatmentNotBookable = 12,
    ConcurrencyConflict = 13,
    NotFound = 14,
    RowVersionOverflow = 15
}

public sealed record CatalogueDomainError(CatalogueErrorCode Code, string Message);

public sealed record CatalogueDomainResult<T>
{
    internal CatalogueDomainResult(bool isSuccess, T? value, CatalogueDomainError? error)
    {
        IsSuccess = isSuccess;
        Value = value;
        Error = error;
    }

    public bool IsSuccess { get; }

    public T? Value { get; }

    public CatalogueDomainError? Error { get; }
}

public static class CatalogueDomainResult
{
    public static CatalogueDomainResult<T> Success<T>(T value) =>
        new(isSuccess: true, value, error: null);

    public static CatalogueDomainResult<T> Failure<T>(CatalogueErrorCode code, string message) =>
        new(isSuccess: false, value: default, new CatalogueDomainError(code, message));

    public static CatalogueDomainResult<T> Failure<T>(CatalogueDomainError error) =>
        new(isSuccess: false, value: default, error);
}

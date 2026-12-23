namespace Janaki.Modules.Catalogue.Domain;

public sealed record TreatmentBookingSnapshot(
    Guid TreatmentId,
    string Code,
    string Name,
    int DefaultDurationMinutes,
    decimal DefaultFeeNpr,
    string CanonicalFeeNpr,
    bool IsActive,
    long RowVersion);

public sealed class Treatment
{
    private Treatment(
        Guid treatmentId,
        TreatmentCode code,
        TreatmentName name,
        TreatmentDuration defaultDuration,
        NprMoney defaultFeeNpr,
        bool isActive,
        long rowVersion,
        DateTimeOffset createdUtc,
        DateTimeOffset updatedUtc)
    {
        TreatmentId = treatmentId;
        Code = code;
        Name = name;
        DefaultDuration = defaultDuration;
        DefaultFeeNpr = defaultFeeNpr;
        IsActive = isActive;
        RowVersion = rowVersion;
        CreatedUtc = createdUtc;
        UpdatedUtc = updatedUtc;
    }

    public Guid TreatmentId { get; }

    public TreatmentCode Code { get; }

    public TreatmentName Name { get; }

    public TreatmentDuration DefaultDuration { get; }

    public NprMoney DefaultFeeNpr { get; }

    public bool IsActive { get; }

    public long RowVersion { get; }

    public DateTimeOffset CreatedUtc { get; }

    public DateTimeOffset UpdatedUtc { get; }

    public static CatalogueDomainResult<Treatment> Create(
        Guid treatmentId,
        TreatmentCode code,
        TreatmentName name,
        TreatmentDuration defaultDuration,
        NprMoney defaultFeeNpr,
        DateTimeOffset createdUtc)
    {
        var guardError = ValidateCreationGuards(treatmentId, createdUtc);
        if (guardError is not null)
        {
            return CatalogueDomainResult.Failure<Treatment>(guardError);
        }

        var treatment = new Treatment(
            treatmentId, code, name, defaultDuration, defaultFeeNpr,
            isActive: true, rowVersion: 1L, createdUtc, createdUtc);
        return CatalogueDomainResult.Success(treatment);
    }

    public static CatalogueDomainResult<Treatment> Rehydrate(
        Guid treatmentId,
        TreatmentCode code,
        TreatmentName name,
        TreatmentDuration defaultDuration,
        NprMoney defaultFeeNpr,
        bool isActive,
        long rowVersion,
        DateTimeOffset createdUtc,
        DateTimeOffset updatedUtc)
    {
        var guardError = ValidateRehydrationGuards(treatmentId, rowVersion, createdUtc, updatedUtc);
        if (guardError is not null)
        {
            return CatalogueDomainResult.Failure<Treatment>(guardError);
        }

        var treatment = new Treatment(
            treatmentId, code, name, defaultDuration, defaultFeeNpr,
            isActive, rowVersion, createdUtc, updatedUtc);
        return CatalogueDomainResult.Success(treatment);
    }

    public CatalogueDomainResult<Treatment> UpdateDetails(
        TreatmentName name,
        TreatmentDuration defaultDuration,
        NprMoney defaultFeeNpr,
        long expectedRowVersion,
        DateTimeOffset updatedUtc)
    {
        var guardError = ValidateMutationGuards(expectedRowVersion, updatedUtc);
        if (guardError is not null)
        {
            return CatalogueDomainResult.Failure<Treatment>(guardError);
        }

        var updated = new Treatment(
            TreatmentId, Code, name, defaultDuration, defaultFeeNpr,
            IsActive, RowVersion + 1L, CreatedUtc, updatedUtc);
        return CatalogueDomainResult.Success(updated);
    }

    public CatalogueDomainResult<Treatment> Deactivate(long expectedRowVersion, DateTimeOffset updatedUtc)
    {
        var guardError = ValidateMutationGuards(expectedRowVersion, updatedUtc);
        if (guardError is not null)
        {
            return CatalogueDomainResult.Failure<Treatment>(guardError);
        }

        if (!IsActive)
        {
            return CatalogueDomainResult.Failure<Treatment>(
                CatalogueErrorCode.AlreadyInactive,
                "Treatment is already inactive.");
        }

        return CatalogueDomainResult.Success(WithActiveState(isActive: false, updatedUtc));
    }

    public CatalogueDomainResult<Treatment> Reactivate(long expectedRowVersion, DateTimeOffset updatedUtc)
    {
        var guardError = ValidateMutationGuards(expectedRowVersion, updatedUtc);
        if (guardError is not null)
        {
            return CatalogueDomainResult.Failure<Treatment>(guardError);
        }

        if (IsActive)
        {
            return CatalogueDomainResult.Failure<Treatment>(
                CatalogueErrorCode.AlreadyActive,
                "Treatment is already active.");
        }

        return CatalogueDomainResult.Success(WithActiveState(isActive: true, updatedUtc));
    }

    public CatalogueDomainResult<TreatmentBookingSnapshot> EnsureBookable()
    {
        if (!IsActive)
        {
            return CatalogueDomainResult.Failure<TreatmentBookingSnapshot>(
                CatalogueErrorCode.InactiveTreatmentNotBookable,
                "Deactivated treatments cannot be selected for new bookings.");
        }

        return CatalogueDomainResult.Success(ToBookingSnapshot());
    }

    public TreatmentBookingSnapshot ToBookingSnapshot() =>
        new(
            TreatmentId,
            Code.Value,
            Name.Value,
            DefaultDuration.Minutes,
            DefaultFeeNpr.Amount,
            DefaultFeeNpr.ToCanonicalString(),
            IsActive,
            RowVersion);

    private Treatment WithActiveState(bool isActive, DateTimeOffset updatedUtc) =>
        new(
            TreatmentId, Code, Name, DefaultDuration, DefaultFeeNpr,
            isActive, RowVersion + 1L, CreatedUtc, updatedUtc);

    private static CatalogueDomainError? ValidateCreationGuards(Guid treatmentId, DateTimeOffset createdUtc)
    {
        if (treatmentId == Guid.Empty)
        {
            return new CatalogueDomainError(CatalogueErrorCode.InvalidTreatmentId, "Treatment ID cannot be empty.");
        }

        return createdUtc.Offset == TimeSpan.Zero
            ? null
            : new CatalogueDomainError(CatalogueErrorCode.InvalidTimestamp, "Timestamps must be UTC.");
    }

    private static CatalogueDomainError? ValidateRehydrationGuards(
        Guid treatmentId,
        long rowVersion,
        DateTimeOffset createdUtc,
        DateTimeOffset updatedUtc)
    {
        var creationError = ValidateCreationGuards(treatmentId, createdUtc);
        if (creationError is not null)
        {
            return creationError;
        }

        if (rowVersion < 1L)
        {
            return new CatalogueDomainError(CatalogueErrorCode.InvalidRowVersion, "Row version must be at least 1.");
        }

        return IsValidUtcUpdate(updatedUtc, createdUtc)
            ? null
            : new CatalogueDomainError(CatalogueErrorCode.InvalidTimestamp, "Updated timestamp must be UTC and not precede creation.");
    }

    private CatalogueDomainError? ValidateMutationGuards(long expectedRowVersion, DateTimeOffset updatedUtc)
    {
        if (expectedRowVersion != RowVersion)
        {
            return new CatalogueDomainError(
                CatalogueErrorCode.ConcurrencyConflict,
                "Treatment was modified concurrently; refresh and retry.");
        }

        return IsValidUtcUpdate(updatedUtc, CreatedUtc)
            ? null
            : new CatalogueDomainError(CatalogueErrorCode.InvalidTimestamp, "Updated timestamp must be UTC and not precede creation.");
    }

    private static bool IsValidUtcUpdate(DateTimeOffset updatedUtc, DateTimeOffset createdUtc) =>
        updatedUtc.Offset == TimeSpan.Zero && updatedUtc >= createdUtc;
}

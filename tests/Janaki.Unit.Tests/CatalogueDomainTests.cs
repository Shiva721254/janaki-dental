using Janaki.Contracts;
using Janaki.Modules.Catalogue.Domain;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class CatalogueDomainTests
{
    private static readonly DateTimeOffset BaseUtc = new(2027, 2, 1, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(" scal-01 ", "SCAL-01")]
    [InlineData("rct_molar_1", "RCT_MOLAR_1")]
    [InlineData("AB", "AB")]
    public void TreatmentCodeNormalizesValidCodes(string raw, string expected)
    {
        var result = TreatmentCode.Create(raw);
        Assert.True(result.IsSuccess);
        Assert.Equal(expected, result.Value!.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("-BAD")]
    [InlineData("BAD-")]
    [InlineData("BAD CODE")]
    [InlineData("CODE$1")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456")]
    public void TreatmentCodeRejectsInvalidCodes(string? raw)
    {
        var result = TreatmentCode.Create(raw);
        Assert.False(result.IsSuccess);
        Assert.Equal(CatalogueErrorCode.InvalidCode, result.Error!.Code);
    }

    [Fact]
    public void TreatmentNameTrimsAndCollapsesInternalWhitespace()
    {
        var result = TreatmentName.Create("  Ultrasonic   Scaling  ");
        Assert.True(result.IsSuccess);
        Assert.Equal("Ultrasonic Scaling", result.Value!.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("X")]
    [InlineData("Scaling\nInjected")]
    [InlineData("Scaling\tTab")]
    public void TreatmentNameRejectsInvalidOrControlCharacterValues(string? raw)
    {
        var result = TreatmentName.Create(raw);
        Assert.False(result.IsSuccess);
        Assert.Equal(CatalogueErrorCode.InvalidName, result.Error!.Code);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(30)]
    [InlineData(480)]
    public void TreatmentDurationAcceptsValidBounds(int minutes)
    {
        var result = TreatmentDuration.Create(minutes);
        Assert.True(result.IsSuccess);
        Assert.Equal(minutes, result.Value.Minutes);
    }

    [Theory]
    [InlineData(-10)]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(481)]
    public void TreatmentDurationRejectsOutOfRangeValues(int minutes)
    {
        var result = TreatmentDuration.Create(minutes);
        Assert.False(result.IsSuccess);
        Assert.Equal(CatalogueErrorCode.InvalidDuration, result.Error!.Code);
    }

    [Theory]
    [InlineData(0, "0.00")]
    [InlineData(1500, "1500.00")]
    [InlineData(2500.5, "2500.50")]
    [InlineData(9999999999.99, "9999999999.99")]
    public void NprMoneyAcceptsExactDecimalAndFormatsCanonically(decimal amount, string expectedCanonical)
    {
        var result = NprMoney.Create(amount);
        Assert.True(result.IsSuccess);
        Assert.Equal(expectedCanonical, result.Value.ToCanonicalString());
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(10000000000.00)]
    public void NprMoneyRejectsOutOfRangeAmounts(decimal amount)
    {
        var result = NprMoney.Create(amount);
        Assert.False(result.IsSuccess);
        Assert.Equal(CatalogueErrorCode.InvalidFeeAmount, result.Error!.Code);
    }

    [Theory]
    [InlineData(100.125)]
    [InlineData(0.001)]
    public void NprMoneyRejectsExcessDecimalPrecisionWithoutSilentRounding(decimal amount)
    {
        var result = NprMoney.Create(amount);
        Assert.False(result.IsSuccess);
        Assert.Equal(CatalogueErrorCode.InvalidFeePrecision, result.Error!.Code);
    }

    [Fact]
    public void TreatmentCreateRejectsEmptyIdAndNonUtcTimestamp()
    {
        var spec = CreateValidSpec("CONS-01", "Dental Consultation", 20, 500.00m);
        var emptyId = Treatment.Create(Guid.Empty, spec.Code, spec.Name, spec.DefaultDuration, spec.DefaultFeeNpr, BaseUtc);
        var localOffset = new DateTimeOffset(2027, 2, 1, 13, 45, 0, TimeSpan.FromMinutes(345));
        var nonUtc = Treatment.Create(Guid.NewGuid(), spec.Code, spec.Name, spec.DefaultDuration, spec.DefaultFeeNpr, localOffset);
        Assert.Equal(CatalogueErrorCode.InvalidTreatmentId, emptyId.Error!.Code);
        Assert.Equal(CatalogueErrorCode.InvalidTimestamp, nonUtc.Error!.Code);
    }

    [Fact]
    public void TreatmentRehydrateRejectsInvalidVersionOrPrecedingUpdatedTimestamp()
    {
        var spec = CreateValidSpec("XRAY-01", "Periapical Imaging", 15, 750.00m);
        var badVersion = Treatment.Rehydrate(
            Guid.NewGuid(), spec.Code, spec.Name, spec.DefaultDuration, spec.DefaultFeeNpr, true, 0L, BaseUtc, BaseUtc);
        var badTimestamp = Treatment.Rehydrate(
            Guid.NewGuid(), spec.Code, spec.Name, spec.DefaultDuration, spec.DefaultFeeNpr, true, 1L, BaseUtc, BaseUtc.AddMinutes(-1));
        Assert.Equal(CatalogueErrorCode.InvalidRowVersion, badVersion.Error!.Code);
        Assert.Equal(CatalogueErrorCode.InvalidTimestamp, badTimestamp.Error!.Code);
    }

    [Fact]
    public async Task CreateTreatmentPersistsActiveVersionOne()
    {
        var service = BuildService(out _, out _);
        var command = new CreateTreatmentCommand(Guid.NewGuid(), "scal-01", "Ultrasonic Scaling", 30, 1500.00m);
        var created = await service.CreateTreatmentAsync(command, CancellationToken.None);
        Assert.True(created.IsSuccess);
        Assert.Equal("SCAL-01", created.Value!.Code.Value);
        Assert.True(created.Value.IsActive);
        Assert.Equal(1L, created.Value.RowVersion);
    }

    [Fact]
    public async Task CreateTreatmentRejectsDuplicateNormalizedCode()
    {
        var service = BuildService(out _, out _);
        await CreateSampleTreatmentAsync(service, "scal-01", "Ultrasonic Scaling", 30, 1500.00m);
        var duplicateCmd = new CreateTreatmentCommand(Guid.NewGuid(), " SCAL-01 ", "Duplicate Scaling", 30, 1500.00m);
        var duplicate = await service.CreateTreatmentAsync(duplicateCmd, CancellationToken.None);
        Assert.False(duplicate.IsSuccess);
        Assert.Equal(CatalogueErrorCode.DuplicateCode, duplicate.Error!.Code);
    }

    [Fact]
    public async Task UpdateTreatmentIncrementsRowVersionAndPreservesExactFee()
    {
        var service = BuildService(out var clock, out _);
        var created = await CreateSampleTreatmentAsync(service, "FILL-01", "Composite Filling", 45, 2500.00m);
        clock.Advance(TimeSpan.FromMinutes(10));
        var cmd = new UpdateTreatmentCommand(created.TreatmentId, "Composite Restoration", 50, 2750.50m, 1L);
        var updated = await service.UpdateTreatmentAsync(cmd, CancellationToken.None);
        Assert.True(updated.IsSuccess);
        Assert.Equal(2L, updated.Value!.RowVersion);
        Assert.Equal("2750.50", updated.Value.DefaultFeeNpr.ToCanonicalString());
    }

    [Fact]
    public async Task UpdateTreatmentRejectsStaleRowVersionWithConcurrencyConflict()
    {
        var service = BuildService(out var clock, out _);
        var created = await CreateSampleTreatmentAsync(service, "FILL-02", "Composite Filling", 45, 2500.00m);
        clock.Advance(TimeSpan.FromMinutes(10));
        await service.UpdateTreatmentAsync(new UpdateTreatmentCommand(created.TreatmentId, "Updated", 50, 2750.50m, 1L), CancellationToken.None);
        var stale = await service.UpdateTreatmentAsync(new UpdateTreatmentCommand(created.TreatmentId, "Stale", 45, 2500.00m, 1L), CancellationToken.None);
        Assert.False(stale.IsSuccess);
        Assert.Equal(CatalogueErrorCode.ConcurrencyConflict, stale.Error!.Code);
    }

    [Fact]
    public async Task DeactivateHidesTreatmentFromNewBookings()
    {
        var service = BuildService(out var clock, out _);
        var created = await CreateSampleTreatmentAsync(service, "EXTR-01", "Simple Extraction", 30, 2000.00m);
        clock.Advance(TimeSpan.FromMinutes(5));
        var deactivated = await service.DeactivateTreatmentAsync(created.TreatmentId, 1L, CancellationToken.None);
        var bookableList = await service.ListBookableTreatmentsAsync(CancellationToken.None);
        var bookingCheck = await service.ResolveBookableTreatmentAsync(created.TreatmentId, CancellationToken.None);
        Assert.True(deactivated.IsSuccess);
        Assert.Empty(bookableList);
        Assert.Equal(CatalogueErrorCode.InactiveTreatmentNotBookable, bookingCheck.Error!.Code);
    }

    [Fact]
    public async Task DeactivatePreservesHistoricalReferenceSnapshot()
    {
        var service = BuildService(out var clock, out _);
        var created = await CreateSampleTreatmentAsync(service, "EXTR-02", "Surgical Extraction", 45, 4500.00m);
        clock.Advance(TimeSpan.FromMinutes(5));
        await service.DeactivateTreatmentAsync(created.TreatmentId, 1L, CancellationToken.None);
        var historical = await service.GetTreatmentForHistoricalReferenceAsync(created.TreatmentId, CancellationToken.None);
        Assert.NotNull(historical);
        Assert.False(historical!.IsActive);
        Assert.Equal("4500.00", historical.CanonicalFeeNpr);
    }

    [Fact]
    public async Task DeactivateAndReactivateEnforceLifecycleTransitions()
    {
        var service = BuildService(out var clock, out _);
        var created = await CreateSampleTreatmentAsync(service, "RCT-01", "Root Canal Therapy", 60, 8500.00m);
        var alreadyActive = await service.ReactivateTreatmentAsync(created.TreatmentId, 1L, CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(2));
        await service.DeactivateTreatmentAsync(created.TreatmentId, 1L, CancellationToken.None);
        var alreadyInactive = await service.DeactivateTreatmentAsync(created.TreatmentId, 2L, CancellationToken.None);
        var reactivated = await service.ReactivateTreatmentAsync(created.TreatmentId, 2L, CancellationToken.None);
        Assert.Equal(CatalogueErrorCode.AlreadyActive, alreadyActive.Error!.Code);
        Assert.Equal(CatalogueErrorCode.AlreadyInactive, alreadyInactive.Error!.Code);
        Assert.True(reactivated.IsSuccess && reactivated.Value!.IsActive && reactivated.Value.RowVersion == 3L);
    }

    [Fact]
    public async Task UnknownTreatmentIdReturnsNotFoundForMutations()
    {
        var service = BuildService(out _, out _);
        var missingId = Guid.NewGuid();
        var update = await service.UpdateTreatmentAsync(new UpdateTreatmentCommand(missingId, "Name", 30, 100m, 1L), CancellationToken.None);
        var deactivate = await service.DeactivateTreatmentAsync(missingId, 1L, CancellationToken.None);
        var reactivate = await service.ReactivateTreatmentAsync(missingId, 1L, CancellationToken.None);
        Assert.Equal(CatalogueErrorCode.NotFound, update.Error!.Code);
        Assert.Equal(CatalogueErrorCode.NotFound, deactivate.Error!.Code);
        Assert.Equal(CatalogueErrorCode.NotFound, reactivate.Error!.Code);
    }

    [Fact]
    public void TreatmentCreateRejectsDefaultDurationAndNullValueObjects()
    {
        var spec = CreateValidSpec("GUARD-01", "Guard Check", 30, 500.00m);
        var defaultDuration = Treatment.Create(Guid.NewGuid(), spec.Code, spec.Name, default, spec.DefaultFeeNpr, BaseUtc);
        var nullCode = Treatment.Create(Guid.NewGuid(), null!, spec.Name, spec.DefaultDuration, spec.DefaultFeeNpr, BaseUtc);
        var nullName = Treatment.Create(Guid.NewGuid(), spec.Code, null!, spec.DefaultDuration, spec.DefaultFeeNpr, BaseUtc);
        Assert.Equal(CatalogueErrorCode.InvalidDuration, defaultDuration.Error!.Code);
        Assert.Equal(CatalogueErrorCode.InvalidCode, nullCode.Error!.Code);
        Assert.Equal(CatalogueErrorCode.InvalidName, nullName.Error!.Code);
    }

    [Fact]
    public void TreatmentRejectsRowVersionOverflowAndSupportsSchemaRehydration()
    {
        var spec = CreateValidSpec("MAXV-01", "Overflow Check", 30, 1000.00m);
        var maxVersion = Treatment.Rehydrate(Guid.NewGuid(), spec.Code, spec.Name, spec.DefaultDuration, spec.DefaultFeeNpr, true, long.MaxValue);
        Assert.True(maxVersion.IsSuccess);
        Assert.Null(maxVersion.Value!.CreatedUtc);
        var update = maxVersion.Value.UpdateDetails(spec.Name, spec.DefaultDuration, spec.DefaultFeeNpr, long.MaxValue, BaseUtc);
        var deactivate = maxVersion.Value.Deactivate(long.MaxValue, BaseUtc);
        Assert.Equal(CatalogueErrorCode.RowVersionOverflow, update.Error!.Code);
        Assert.Equal(CatalogueErrorCode.RowVersionOverflow, deactivate.Error!.Code);
    }

    [Fact]
    public async Task UnknownTreatmentIdReturnsNotFoundForReads()
    {
        var service = BuildService(out _, out _);
        var missingId = Guid.NewGuid();
        var resolve = await service.ResolveBookableTreatmentAsync(missingId, CancellationToken.None);
        var historical = await service.GetTreatmentForHistoricalReferenceAsync(missingId, CancellationToken.None);
        Assert.Equal(CatalogueErrorCode.NotFound, resolve.Error!.Code);
        Assert.Null(historical);
    }

    private static ValidatedTreatmentSpec CreateValidSpec(string code, string name, int minutes, decimal fee)
    {
        var validator = new TreatmentValidator();
        var result = validator.ValidateSpecification(code, name, minutes, fee);
        Assert.True(result.IsSuccess);
        return result.Value!;
    }

    private static TreatmentCatalogueDomainService BuildService(
        out FakeClinicClock clock,
        out InMemoryTestTreatmentRepository repository)
    {
        clock = new FakeClinicClock(BaseUtc);
        repository = new InMemoryTestTreatmentRepository();
        return new TreatmentCatalogueDomainService(repository, new TreatmentValidator(), clock);
    }

    private static async Task<Treatment> CreateSampleTreatmentAsync(
        TreatmentCatalogueDomainService service,
        string code,
        string name,
        int minutes,
        decimal fee)
    {
        var result = await service.CreateTreatmentAsync(
            new CreateTreatmentCommand(Guid.NewGuid(), code, name, minutes, fee),
            CancellationToken.None);
        Assert.True(result.IsSuccess);
        return result.Value!;
    }

    private sealed class FakeClinicClock(DateTimeOffset currentUtc) : IClinicClock
    {
        public DateTimeOffset UtcNow { get; private set; } = currentUtc;

        public string ClinicTimeZoneId => "Asia/Kathmandu";

        public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) =>
            utcInstant.ToOffset(TimeSpan.FromMinutes(345));

        public void Advance(TimeSpan delta) => UtcNow = UtcNow.Add(delta);
    }

    private sealed class InMemoryTestTreatmentRepository : ITreatmentRepository
    {
        private readonly Dictionary<Guid, Treatment> _byId = [];

        public Task<Treatment?> GetByIdAsync(Guid treatmentId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_byId.GetValueOrDefault(treatmentId));
        }

        public Task<Treatment?> GetByCodeAsync(TreatmentCode code, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var match = _byId.Values.FirstOrDefault(t => t.Code == code);
            return Task.FromResult(match);
        }

        public Task<IReadOnlyList<Treatment>> ListAsync(bool includeInactive, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<Treatment> items = _byId.Values
                .Where(t => includeInactive || t.IsActive)
                .ToArray();
            return Task.FromResult(items);
        }

        public Task<bool> ExistsByCodeAsync(TreatmentCode code, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_byId.Values.Any(t => t.Code == code));
        }

        public Task SaveAsync(Treatment treatment, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _byId[treatment.TreatmentId] = treatment;
            return Task.CompletedTask;
        }
    }
}

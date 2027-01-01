using Janaki.Contracts;
using Janaki.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class SyntheticDemoStoresTests
{
    [Fact]
    public async Task DefaultInMemoryFallbackPreservesUnavailableP03Persistence()
    {
        await using var provider = BuildProvider(enableSyntheticDemoStores: false);
        using var scope = provider.CreateScope();
        var patients = scope.ServiceProvider.GetRequiredService<IPatientRepository>();
        var appointments = scope.ServiceProvider.GetRequiredService<IAppointmentRepository>();
        var catalogue = scope.ServiceProvider.GetRequiredService<ITreatmentCatalogueStore>();
        var tx = scope.ServiceProvider.GetRequiredService<IClinicTransactionScope>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => patients.FindAsync(Guid.NewGuid(), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => appointments.FindAsync(Guid.NewGuid(), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => catalogue.ListAsync(false, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => tx.ExecuteAsync(_ => Task.FromResult(1), CancellationToken.None));
    }

    [Fact]
    public async Task SyntheticDemoStoresTransactionScopeExecutesAndEnforcesActive()
    {
        await using var provider = BuildProvider(enableSyntheticDemoStores: true);
        using var scope = provider.CreateScope();
        var tx = scope.ServiceProvider.GetRequiredService<IClinicTransactionScope>();

        Assert.Throws<InvalidOperationException>(() => tx.RequireActive());
        var result = await tx.ExecuteAsync(_ =>
        {
            tx.RequireActive();
            return Task.FromResult(42);
        }, CancellationToken.None);

        Assert.Equal(42, result);
        Assert.Throws<InvalidOperationException>(() => tx.RequireActive());
    }

    [Fact]
    public async Task SyntheticDemoStoresPatientRepositorySupportsCrudAndCas()
    {
        await using var provider = BuildProvider(enableSyntheticDemoStores: true);
        var repo = provider.GetRequiredService<IPatientRepository>();
        var patient = CreatePatient("JDC-SYN-1001", "Asha Adhikari", "9800001001");

        Assert.True(await repo.TryInsertAsync(patient, CancellationToken.None));
        Assert.False(await repo.TryInsertAsync(patient, CancellationToken.None));
        Assert.NotNull(await repo.FindForBookingAsync(patient.PatientId, CancellationToken.None));
        Assert.Single(await repo.SearchAsync(new("asha adhikari", null), null, 10, CancellationToken.None));
        Assert.False(await repo.TryUpdateAsync(patient with { RowVersion = 2 }, expectedRowVersion: 9, CancellationToken.None));
        Assert.True(await repo.TryUpdateAsync(patient with { FullName = "Asha B.", RowVersion = 2 }, expectedRowVersion: 1, CancellationToken.None));
        Assert.Equal("Asha B.", (await repo.FindAsync(patient.PatientId, CancellationToken.None))?.FullName);
    }

    [Fact]
    public async Task SyntheticDemoStoresAppointmentRepositoryDetectsChairOverlapAndCas()
    {
        await using var provider = BuildProvider(enableSyntheticDemoStores: true);
        var repo = provider.GetRequiredService<IAppointmentRepository>();
        var start = new DateTimeOffset(2027, 1, 2, 4, 0, 0, TimeSpan.Zero);
        var first = CreateAppointment(chair: 1, start, start.AddMinutes(30));
        var otherChair = CreateAppointment(chair: 2, start.AddMinutes(15), start.AddMinutes(45));

        Assert.Equal(AppointmentWriteOutcome.Applied, await repo.TryInsertAsync(first, CancellationToken.None));
        Assert.Equal(AppointmentWriteOutcome.ChairConflict, await repo.TryInsertAsync(CreateAppointment(1, start.AddMinutes(15), start.AddMinutes(45)), CancellationToken.None));
        Assert.Equal(AppointmentWriteOutcome.Applied, await repo.TryInsertAsync(otherChair, CancellationToken.None));
        Assert.Equal(AppointmentWriteOutcome.VersionConflict, await repo.TryUpdateAsync(first with { RowVersion = 2 }, 9, CancellationToken.None));
        Assert.Equal(AppointmentWriteOutcome.ChairConflict, await repo.TryUpdateAsync(otherChair with { ChairNumber = 1, RowVersion = 2 }, 1, CancellationToken.None));
    }

    [Fact]
    public async Task SyntheticDemoStoresPatientAssignmentRepositoryReturnsActiveAssignedPatients()
    {
        await using var provider = BuildProvider(enableSyntheticDemoStores: true);
        var appointments = provider.GetRequiredService<IAppointmentRepository>();
        var assignments = provider.GetRequiredService<IPatientAssignmentRepository>();
        var dentistId = Guid.NewGuid();
        var now = new DateTimeOffset(2027, 1, 2, 4, 0, 0, TimeSpan.Zero);
        var active = CreateAppointment(1, now.AddMinutes(10), now.AddMinutes(40), dentistId);

        await appointments.TryInsertAsync(active, CancellationToken.None);
        await appointments.TryInsertAsync(CreateAppointment(2, now.AddMinutes(10), now.AddMinutes(40), dentistId, AppointmentStatus.Cancelled), CancellationToken.None);
        var assigned = await assignments.GetAssignedPatientIdsAsync(dentistId, now, CancellationToken.None);
        Assert.Equal([active.PatientId], assigned);
    }

    [Fact]
    public async Task SyntheticDemoStoresTreatmentCatalogueStoreSupportsCrudAndCas()
    {
        await using var provider = BuildProvider(enableSyntheticDemoStores: true);
        var store = provider.GetRequiredService<ITreatmentCatalogueStore>();
        var record = new TreatmentRecord(Guid.NewGuid(), "SYN-SCALING", "Scaling", 30, 1500m, true, 1);

        Assert.Equal(TreatmentWriteOutcome.Applied, await store.TryInsertAsync(record, CancellationToken.None));
        Assert.Equal(TreatmentWriteOutcome.DuplicateCode, await store.TryInsertAsync(record with { TreatmentId = Guid.NewGuid() }, CancellationToken.None));
        Assert.NotNull(await store.FindByCodeAsync("SYN-SCALING", CancellationToken.None));
        Assert.Equal(TreatmentWriteOutcome.ConcurrencyConflict, await store.TryUpdateCompareAndSwapAsync(record with { RowVersion = 2 }, 5, CancellationToken.None));
        Assert.Equal(TreatmentWriteOutcome.Applied, await store.TryUpdateCompareAndSwapAsync(record with { Name = "Deep Scaling", RowVersion = 2 }, 1, CancellationToken.None));
        Assert.Equal(TreatmentWriteOutcome.NotFound, await store.TryUpdateCompareAndSwapAsync(record with { TreatmentId = Guid.NewGuid() }, 1, CancellationToken.None));
    }

    private static ServiceProvider BuildProvider(bool enableSyntheticDemoStores) =>
        new ServiceCollection()
            .AddJanakiInfrastructure(allowInMemoryFallback: true, enableSyntheticDemoStores: enableSyntheticDemoStores)
            .BuildServiceProvider();

    private static PatientRecord CreatePatient(string clinicNumber, string fullName, string phone)
    {
        var now = new DateTimeOffset(2027, 1, 2, 4, 0, 0, TimeSpan.Zero);
        return new(Guid.NewGuid(), clinicNumber, fullName, phone, new DateOnly(1992, 5, 1), string.Empty, true, 1, now, now);
    }

    private static AppointmentRecord CreateAppointment(
        int chair,
        DateTimeOffset start,
        DateTimeOffset end,
        Guid? dentistId = null,
        string status = AppointmentStatus.Scheduled) =>
        new(Guid.NewGuid(), Guid.NewGuid(), dentistId ?? Guid.NewGuid(), null, chair, start, end, status, 1);
}

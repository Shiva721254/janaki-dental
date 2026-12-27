using Janaki.Contracts;
using Janaki.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Fact]
    public async Task PatientSyncParticipantUsesNormalizedFieldsAndExistingLifecycle()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var actor = await SeedAccountAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var create = SyncPatientRequest();
        await AssertEquivalentPatientHashAsync(scope, actor, create);
        Assert.Equal(new("accepted", 1L), await ApplyMutationAsync(scope, actor, new SyncPatientCreate(create)));
        await AssertSyncPatientLifecycleAsync(scope, actor, create);
    }

    private static async Task AssertEquivalentPatientHashAsync(IServiceScope scope, Guid actor, CreatePatientRequest create)
    {
        var equivalent = create with { ClinicNumber = create.ClinicNumber.ToLowerInvariant(), Demographics = create.Demographics with { FullName = "  Synthetic    Sync Patient  ", Phone = "980-1234567" } };
        var first = await PrepareFingerprintAsync(scope, actor, new SyncPatientCreate(create));
        var second = await PrepareFingerprintAsync(scope, actor, new SyncPatientCreate(equivalent));
        Assert.Equal(first, second);
        Assert.NotEqual(first, await PrepareFingerprintAsync(scope, actor, new SyncPatientCreate(create with { ConfirmDuplicate = true })));
    }

    private static async Task AssertSyncPatientLifecycleAsync(IServiceScope scope, Guid actor, CreatePatientRequest create)
    {
        var update = new SyncPatientUpdate(create.PatientId, new(1, create.Demographics with { FullName = "Synthetic Updated Patient" }));
        Assert.Equal(new("accepted", 2L), await ApplyMutationAsync(scope, actor, update));
        Assert.Equal("conflict", (await ApplyMutationAsync(scope, actor, update)).Outcome);
        Assert.Equal(new("accepted", 3L), await ApplyMutationAsync(scope, actor, new SyncPatientDeactivate(create.PatientId, 2)));
        var patient = await scope.ServiceProvider.GetRequiredService<IPatientManagementPort>().GetAsync(actor, create.PatientId, CancellationToken.None);
        Assert.False(patient!.IsActive);
    }

    [Fact]
    public async Task AppointmentSyncParticipantUsesExistingCollisionAndVersionRules()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var request = BookingRequest(setup);
        Assert.Equal(new("accepted", 1L), await ApplyMutationAsync(scope, setup.Reception, new SyncAppointmentCreate(request)));
        Assert.Equal("chair_conflict", (await ApplyMutationAsync(scope, setup.Reception, new SyncAppointmentCreate(BookingRequest(setup)))).Outcome);
        await AssertSyncAppointmentLifecycleAsync(scope, setup, request);
    }

    private static async Task AssertSyncAppointmentLifecycleAsync(IServiceScope scope, BookingSetup setup, CreateAppointmentRequest request)
    {
        var move = new SyncAppointmentReschedule(request.AppointmentId, new(1, request.Slot with { ChairNumber = 2 }));
        Assert.Equal(new("accepted", 2L), await ApplyMutationAsync(scope, setup.Reception, move));
        Assert.Equal("version_or_lifecycle_conflict", (await ApplyMutationAsync(scope, setup.Reception, move)).Outcome);
        var cancel = new SyncAppointmentStatus(request.AppointmentId, new(2, AppointmentStatus.Cancelled));
        Assert.Equal(new("accepted", 3L), await ApplyMutationAsync(scope, setup.Reception, cancel));
        Assert.Equal(AppointmentStatus.Cancelled, (await AppointmentService(scope).GetAsync(setup.Reception, request.AppointmentId, CancellationToken.None))!.Status);
    }

    [Fact]
    public async Task SyncParticipantsRequireTransactionAndDenyReadOnlyActorsBeforeFingerprint()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var patient = new SyncPatientCreate(SyncPatientRequest());
        await Assert.ThrowsAsync<InvalidOperationException>(() => Participant(scope, patient).PrepareAsync(setup.Reception, patient, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => PrepareFingerprintAsync(scope, setup.Dentist, patient));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => PrepareFingerprintAsync(scope, setup.Dentist, new SyncAppointmentCreate(BookingRequest(setup))));
    }

    private static Task<byte[]> PrepareFingerprintAsync(IServiceScope scope, Guid actor, OfflineMutation mutation) =>
        Transaction(scope).ExecuteAsync(async ct => new CanonicalSyncFingerprint().Compute((await Participant(scope, mutation).PrepareAsync(actor, mutation, ct)).Canonical), CancellationToken.None);

    private static Task<SyncBusinessOutcome> ApplyMutationAsync(IServiceScope scope, Guid actor, OfflineMutation mutation) =>
        Transaction(scope).ExecuteAsync(async ct => await (await Participant(scope, mutation).PrepareAsync(actor, mutation, ct)).ApplyAsync(ct), CancellationToken.None);

    private static ISyncMutationParticipant Participant(IServiceScope scope, OfflineMutation mutation) =>
        Assert.Single(scope.ServiceProvider.GetServices<ISyncMutationParticipant>(), participant => participant.Supports(mutation));

    private static CreatePatientRequest SyncPatientRequest() => new(Guid.NewGuid(), "SYNC-" + Guid.NewGuid().ToString("N"),
        new("Synthetic Sync Patient", "9801234567", new DateOnly(2000, 1, 1), "Synthetic note"));
}

using Janaki.Contracts;
using Janaki.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class P03PersistenceFallbackTests
{
    [Fact]
    public async Task SyntheticAccessFallbackCannotExecuteP03Transactions()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var transaction = scope.ServiceProvider.GetRequiredService<IClinicTransactionScope>();
        var invoked = false;
        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.ExecuteAsync(_ => Task.FromResult(invoked = true), CancellationToken.None));
        Assert.False(invoked);
    }

    [Fact]
    public async Task SyntheticAccessFallbackCannotReadOrWriteCatalogue()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<ITreatmentCatalogueStore>();
        var record = new TreatmentRecord(Guid.NewGuid(), "SYNTH", "Synthetic", 30, 100m, true, 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.FindByIdAsync(record.TreatmentId, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ListAsync(false, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TryInsertAsync(record, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TryUpdateCompareAndSwapAsync(record, 1, CancellationToken.None));
    }

    [Fact]
    public async Task SyntheticAccessFallbackCannotReadOrAppendSyncReceipts()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<ISyncOperationLogStore>();
        var binding = new SyncOperationBinding(Guid.NewGuid(), Guid.NewGuid(), "synthetic", new byte[32]);
        var entry = new SyncOperationLogEntry(binding, Guid.NewGuid(), new("c3ludGhldGlj", new string('A', 86)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ReadForReplayAsync(binding, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.AppendAsync(entry, CancellationToken.None));
    }

    [Fact]
    public async Task SyntheticAccessFallbackCannotPersistOrConsumeRecoveryChallenges()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IOfflineRecoveryChallengeStore>();
        var challenge = new OfflineRecoveryChallenge(Guid.NewGuid(), new(Guid.NewGuid(), 1, Guid.NewGuid(), "synthetic", "reception_schedule"),
            Guid.NewGuid(), DateTimeOffset.UtcNow, new string('A', 64), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(2), false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TryCreateAsync(challenge, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.FindAsync(challenge.ChallengeId, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TryConsumeAsync(challenge, CancellationToken.None));
    }

    [Fact]
    public async Task SyntheticAccessFallbackCannotPersistRecoveryEnrollmentIntent()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IOfflineRecoveryEnrollmentIntentStore>();
        var binding = new OfflineRecoveryBinding(Guid.NewGuid(), 1, Guid.NewGuid(), "synthetic", "reception_schedule");
        var session = new SessionValidationResult(true, null, Guid.NewGuid(), binding.AccountId, binding.DeviceId,
            [ClinicRole.Receptionist], [ClinicPermissions.AppointmentsRead], DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TryCreateAsync(binding, session, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.FindAsync(binding.RecordId, CancellationToken.None));
    }

    [Fact]
    public async Task SyntheticAccessFallbackCannotRecordOrReadRecoveryStepUpEvidence()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IOfflineRecoveryChallengeStore>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.FindStepUpAsync(Guid.NewGuid(), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TryRecordStepUpAsync(null!, null!, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.FindReservationAsync(Guid.NewGuid(), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TryReserveEvidenceAsync(null!, null!, CancellationToken.None));
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddJanakiInfrastructure(allowInMemoryFallback: true);
        return services.BuildServiceProvider();
    }
}

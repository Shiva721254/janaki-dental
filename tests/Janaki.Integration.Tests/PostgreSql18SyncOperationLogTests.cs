using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Fact]
    public async Task ConcurrentSyncRetriesPersistOneExactReceipt()
    {
        using var provider = BuildProvider();
        var entry = SampleSyncEntry();
        var results = await Task.WhenAll(ReplayOrAppendAsync(provider, entry), ReplayOrAppendAsync(provider, entry));
        Assert.Single(results, result => result.Status == SyncReplayStatus.Missing);
        var replay = Assert.Single(results, result => result.Status == SyncReplayStatus.ExactMatch);
        Assert.Equal(entry.Receipt, replay.Receipt);
        Assert.Equal(replay, await ReplayOrAppendAsync(provider, entry));
    }

    [Fact]
    public async Task ReplayDoesNotDiscloseReceiptForWrongActorDeviceOrHash()
    {
        using var provider = BuildProvider();
        var entry = SampleSyncEntry();
        await ReplayOrAppendAsync(provider, entry);
        await AssertDeniedReplayAsync(provider, entry with { Binding = entry.Binding with { ActorAccountId = Guid.NewGuid() } }, SyncReplayStatus.IdentityMismatch);
        await AssertDeniedReplayAsync(provider, entry with { Binding = entry.Binding with { DeviceId = "other-device" } }, SyncReplayStatus.IdentityMismatch);
        await AssertDeniedReplayAsync(provider, entry with { Binding = entry.Binding with { PayloadHash = new byte[32] } }, SyncReplayStatus.PayloadHashMismatch);
        Assert.Equal(entry.Receipt, (await ReplayOrAppendAsync(provider, entry)).Receipt);
    }

    [Fact]
    public async Task BusinessSyncAndAuditRollBackTogetherOnLaterFailure()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var entry = SampleSyncEntry();
        var appointment = Sample();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Transaction(scope).ExecuteAsync(ct => WriteThenFailAsync(scope, appointment, entry, ct), CancellationToken.None));
        Assert.Null(await Repository(scope).FindAsync(appointment.AppointmentId, CancellationToken.None));
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<IActivityAuditStore>().ListRecentAsync(10, CancellationToken.None));
        var replay = await Transaction(scope).ExecuteAsync(ct => SyncStore(scope).ReadForReplayAsync(entry.Binding, ct), CancellationToken.None);
        Assert.Equal(SyncReplayStatus.Missing, replay.Status);
    }

    [Fact]
    public async Task SyncStoreRejectsReadAndAppendOutsideClinicTransaction()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var entry = SampleSyncEntry();
        await Assert.ThrowsAsync<InvalidOperationException>(() => SyncStore(scope).ReadForReplayAsync(entry.Binding, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => SyncStore(scope).AppendAsync(entry, CancellationToken.None));
    }

    [Theory]
    [InlineData("UPDATE access.sync_operation_log SET receipt_payload='YQ';")]
    [InlineData("DELETE FROM access.sync_operation_log;")]
    [InlineData("TRUNCATE access.sync_operation_log;")]
    public async Task RuntimeRoleCannotMutateExistingSyncLog(string sql)
    {
        await using var connection = new NpgsqlConnection(RuntimeConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        var failure = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
    }

    private static async Task<bool> WriteThenFailAsync(IServiceScope scope, AppointmentRecord appointment, SyncOperationLogEntry entry, CancellationToken ct)
    {
        Assert.Equal(SyncReplayStatus.Missing, (await SyncStore(scope).ReadForReplayAsync(entry.Binding, ct)).Status);
        Assert.Equal(AppointmentWriteOutcome.Applied, await Repository(scope).TryInsertAsync(appointment, ct));
        await SyncStore(scope).AppendAsync(entry, ct);
        var audit = new ActivityAuditEntry(Guid.NewGuid(), Start, entry.Binding.ActorAccountId, entry.Binding.ActorAccountId,
            "sync.operation", "appointment", appointment.AppointmentId.ToString(), "accepted");
        await scope.ServiceProvider.GetRequiredService<IActivityAuditStore>().AppendAsync(audit, ct);
        throw new InvalidOperationException("Synthetic later transaction failure.");
    }

    private static async Task AssertDeniedReplayAsync(ServiceProvider provider, SyncOperationLogEntry entry, SyncReplayStatus status)
    {
        var result = await ReplayOrAppendAsync(provider, entry);
        Assert.Equal(status, result.Status);
        Assert.Null(result.Receipt);
    }

    private static async Task<SyncReplayResult> ReplayOrAppendAsync(ServiceProvider provider, SyncOperationLogEntry entry)
    {
        using var scope = provider.CreateScope();
        return await Transaction(scope).ExecuteAsync(ct => ReplayOrAppendAsync(SyncStore(scope), entry, ct), CancellationToken.None);
    }

    private static async Task<SyncReplayResult> ReplayOrAppendAsync(ISyncOperationLogStore store, SyncOperationLogEntry entry, CancellationToken ct)
    {
        var replay = await store.ReadForReplayAsync(entry.Binding, ct);
        if (replay.Status == SyncReplayStatus.Missing) await store.AppendAsync(entry, ct);
        return replay;
    }

    private static ISyncOperationLogStore SyncStore(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<ISyncOperationLogStore>();

    // Opaque synthetic envelope for storage-only testing; cryptographic signer is independently tested.
    private static SyncOperationLogEntry SampleSyncEntry() => new(
        new(Guid.NewGuid(), Guid.NewGuid(), "synthetic-sync-device", Enumerable.Repeat((byte)42, 32).ToArray()),
        Guid.NewGuid(), new("c3ludGhldGlj", new string('A', 86)));
}

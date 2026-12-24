using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Fact]
    public async Task RecoveryIntentBindsLiveAccountDeviceRolesAndCreatesAudit()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var result = await CreateRecoveryIntentAsync(provider, identity.Token);
        Assert.True(result.Created);
        var intent = await FindRecoveryIntentAsync(provider, result.IntentId!.Value);
        Assert.NotNull(intent);
        await AssertRecoveryIntentAsync(scope, identity, intent);
    }

    [Fact]
    public async Task ConcurrentRecoveryIntentsCannotReplaceExistingMetadata()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var attempts = await Task.WhenAll(CreateRecoveryIntentAsync(provider, identity.Token), CreateRecoveryIntentAsync(provider, identity.Token));
        var winner = Assert.Single(attempts, attempt => attempt.Created);
        Assert.Null(Assert.Single(attempts, attempt => !attempt.Created).IntentId);
        Assert.False((await CreateRecoveryIntentAsync(provider, identity.Token)).Created);
        Assert.NotNull(await FindRecoveryIntentAsync(provider, winner.IntentId!.Value));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("stale")]
    [InlineData("clinical")]
    [InlineData("unknown")]
    public async Task RecoveryIntentDeniesInvalidSessionOrPartition(string scenario)
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist, scenario == "stale" ? -5 : -1);
        var token = scenario == "missing" ? string.Empty : identity.Token;
        var partition = scenario is "clinical" or "unknown" ? scenario : "reception_schedule";
        Assert.Equal(new(false, null), await CreateRecoveryIntentAsync(provider, token, partition));
        var entries = await scope.ServiceProvider.GetRequiredService<IActivityAuditStore>().ListRecentAsync(10, CancellationToken.None);
        Assert.Contains(entries, e => e.Action == "offline_recovery.intent" && e.Outcome == "denied");
    }

    [Fact]
    public async Task RecoveryIntentPersistenceRejectsChangedSnapshotAndRotatedCredential()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var session = await scope.ServiceProvider.GetRequiredService<IAccessAuthenticationPort>().ValidateSessionAsync(identity.Token, CancellationToken.None);
        var binding = new OfflineRecoveryBinding(Guid.NewGuid(), 1, identity.Account, identity.Device, "reception_schedule");
        await AssertRecoveryIntentSnapshotMismatchAsync(scope, session, binding);
        await scope.ServiceProvider.GetRequiredService<IDeviceStore>().ReactivateWithNewCredentialAsync(identity.Device, "synthetic-intent-rotated", DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.False(await Transaction(scope).ExecuteAsync(ct => RecoveryIntentStore(scope).TryCreateAsync(binding, session, ct), CancellationToken.None));
        Assert.Null(await FindRecoveryIntentAsync(provider, binding.RecordId));
    }

    [Fact]
    public async Task RecoveryIntentRollsBackWhenFinalAuditFails()
    {
        using var failing = BuildProvider(failFinalAuditAction: "offline_recovery.intent");
        using var scope = failing.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateRecoveryIntentAsync(failing, identity.Token));
        using var retry = BuildProvider();
        Assert.True((await CreateRecoveryIntentAsync(retry, identity.Token)).Created);
        var entries = await scope.ServiceProvider.GetRequiredService<IActivityAuditStore>().ListRecentAsync(10, CancellationToken.None);
        Assert.Single(entries, e => e.Action == "offline_recovery.intent" && e.Outcome == "created");
    }

    [Fact]
    public async Task RecoveryIntentRuntimeRoleCannotUpdateDeleteOrTruncateMetadata()
    {
        await using var connection = new NpgsqlConnection(RuntimeConnectionString());
        await connection.OpenAsync();
        string[] statements = ["UPDATE access.offline_recovery_enrollment_intent SET recovery_version = 2;",
            "DELETE FROM access.offline_recovery_enrollment_intent;", "TRUNCATE access.offline_recovery_enrollment_intent;"];
        foreach (var sql in statements)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            var failure = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
        }
    }

    private static async Task AssertRecoveryIntentAsync(IServiceScope scope, SyncTestIdentity identity, OfflineRecoveryEnrollmentIntent intent)
    {
        Assert.Equal(identity.Account, intent.Binding.AccountId);
        Assert.Equal(identity.Device, intent.Binding.DeviceId);
        Assert.Equal("reception_schedule", intent.Binding.Partition);
        Assert.Equal(ClinicRole.Receptionist, Assert.Single(intent.IntendedRoles));
        Assert.Equal(1, intent.DeviceCredentialVersion);
        Assert.True(intent.CreatedUtc >= intent.MfaVerifiedUtc);
        var entries = await scope.ServiceProvider.GetRequiredService<IActivityAuditStore>().ListRecentAsync(10, CancellationToken.None);
        Assert.Contains(entries, e => e.ActorAccountId == identity.Account && e.ResourceId == intent.Binding.RecordId.ToString("D") &&
            e.Action == "offline_recovery.intent" && e.Outcome == "created");
    }

    private static async Task AssertRecoveryIntentSnapshotMismatchAsync(IServiceScope scope, SessionValidationResult session, OfflineRecoveryBinding binding)
    {
        var store = RecoveryIntentStore(scope);
        var altered = session with { Roles = [ClinicRole.Administrator] };
        Assert.False(await Transaction(scope).ExecuteAsync(ct => store.TryCreateAsync(binding, altered, ct), CancellationToken.None));
        var other = binding with { AccountId = Guid.NewGuid() };
        Assert.False(await Transaction(scope).ExecuteAsync(ct => store.TryCreateAsync(other, session, ct), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TryCreateAsync(binding, session, CancellationToken.None));
    }

    private static async Task<OfflineRecoveryIntentResult> CreateRecoveryIntentAsync(ServiceProvider provider, string token, string partition = "reception_schedule")
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IOfflineRecoveryEnrollmentIntentService>().CreateAsync(token, partition, CancellationToken.None);
    }

    private static async Task<OfflineRecoveryEnrollmentIntent?> FindRecoveryIntentAsync(ServiceProvider provider, Guid id)
    {
        using var scope = provider.CreateScope();
        return await Transaction(scope).ExecuteAsync(ct => RecoveryIntentStore(scope).FindAsync(id, ct), CancellationToken.None);
    }

    private static IOfflineRecoveryEnrollmentIntentStore RecoveryIntentStore(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IOfflineRecoveryEnrollmentIntentStore>();
}

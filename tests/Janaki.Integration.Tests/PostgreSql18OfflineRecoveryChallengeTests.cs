using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Fact]
    public async Task RecoveryChallengeConcurrentConsumptionHasExactlyOneCommittedWinner()
    {
        using var provider = BuildProvider();
        var challenge = await SeedRecoveryChallengeAsync(provider);
        var results = await Task.WhenAll(ConsumeRecoveryAsync(provider, challenge), ConsumeRecoveryAsync(provider, challenge));
        Assert.Single(results, result => result);
        Assert.True((await ReadRecoveryAsync(provider, challenge.ChallengeId))!.IsConsumed);
        Assert.False(await ConsumeRecoveryAsync(provider, challenge));
    }

    [Fact]
    public async Task RecoveryChallengeRejectsEveryChangedBindingAndPreservesOriginal()
    {
        using var provider = BuildProvider();
        var challenge = await SeedRecoveryChallengeAsync(provider);
        foreach (var changed in ChangedRecoveryChallenges(challenge))
            Assert.False(await ConsumeRecoveryAsync(provider, changed));
        Assert.Equal(challenge, await ReadRecoveryAsync(provider, challenge.ChallengeId));
        Assert.True(await ConsumeRecoveryAsync(provider, challenge));
    }

    [Fact]
    public async Task RecoveryChallengeCannotBeRecreatedOrReadOutsideTransaction()
    {
        using var provider = BuildProvider();
        var challenge = await SeedRecoveryChallengeAsync(provider);
        using var scope = provider.CreateScope();
        var store = RecoveryStore(scope);
        Assert.False(await Transaction(scope).ExecuteAsync(ct => store.TryCreateAsync(challenge, ct), CancellationToken.None));
        Assert.False(await Transaction(scope).ExecuteAsync(ct => store.TryCreateAsync(challenge with { IsConsumed = true }, ct), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.FindAsync(challenge.ChallengeId, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TryConsumeAsync(challenge, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TryCreateAsync(challenge, CancellationToken.None));
    }

    [Fact]
    public async Task RecoveryConsumptionAndAuditRollbackTogetherOnFailure()
    {
        using var provider = BuildProvider();
        var challenge = await SeedRecoveryChallengeAsync(provider);
        using var scope = provider.CreateScope();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Transaction(scope).ExecuteAsync(ct => ConsumeAuditThenFailAsync(scope, challenge, ct), CancellationToken.None));
        Assert.False((await ReadRecoveryAsync(provider, challenge.ChallengeId))!.IsConsumed);
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<IActivityAuditStore>().ListRecentAsync(10, CancellationToken.None));
        Assert.True(await ConsumeRecoveryAsync(provider, challenge));
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("stale_mfa")]
    [InlineData("revoked")]
    [InlineData("blocked")]
    [InlineData("rotated")]
    public async Task RecoveryConsumptionDeniesExpiredChallengeOrIneligibleLiveSession(string scenario)
    {
        using var provider = BuildProvider();
        var challenge = await SeedRecoveryChallengeAsync(provider, scenario);
        await InvalidateRecoverySessionAsync(provider, challenge, scenario);
        Assert.False(await ConsumeRecoveryAsync(provider, challenge));
        Assert.False((await ReadRecoveryAsync(provider, challenge.ChallengeId))!.IsConsumed);
    }

    [Theory]
    [InlineData("UPDATE access.offline_recovery_challenge SET recovery_version = 2;")]
    [InlineData("DELETE FROM access.offline_recovery_challenge;")]
    [InlineData("TRUNCATE access.offline_recovery_challenge CASCADE;")]
    [InlineData("UPDATE access.offline_recovery_consumption SET consumed_utc = clock_timestamp();")]
    [InlineData("DELETE FROM access.offline_recovery_consumption;")]
    [InlineData("TRUNCATE access.offline_recovery_consumption;")]
    [InlineData("UPDATE access.offline_recovery_step_up SET verified_utc = clock_timestamp();")]
    [InlineData("DELETE FROM access.offline_recovery_step_up;")]
    [InlineData("TRUNCATE access.offline_recovery_step_up;")]
    [InlineData("UPDATE access.offline_recovery_candidate_reservation SET reserved_utc = clock_timestamp();")]
    [InlineData("DELETE FROM access.offline_recovery_candidate_reservation;")]
    [InlineData("TRUNCATE access.offline_recovery_candidate_reservation;")]
    public async Task RuntimeRoleCannotRewriteRecoveryChallengeOrConsumption(string sql)
    {
        await using var connection = new NpgsqlConnection(RuntimeConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        var failure = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
    }

    private static async Task<OfflineRecoveryChallenge> SeedRecoveryChallengeAsync(ServiceProvider provider, string scenario = "valid")
    {
        using var scope = provider.CreateScope();
        var offset = scenario is "expired" ? -3 : scenario is "stale_mfa" ? -6 : -1;
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist, offset);
        var auth = scope.ServiceProvider.GetRequiredService<IAccessAuthenticationPort>();
        var session = await auth.ValidateSessionAsync(identity.Token, CancellationToken.None);
        Assert.True(session.IsValid);
        var challenge = BuildRecoveryChallenge(session, scenario);
        Assert.True(await Transaction(scope).ExecuteAsync(ct => RecoveryStore(scope).TryCreateAsync(challenge, ct), CancellationToken.None));
        return (await ReadRecoveryAsync(provider, challenge.ChallengeId))!;
    }

    private static OfflineRecoveryChallenge BuildRecoveryChallenge(SessionValidationResult session, string scenario)
    {
        var now = DateTimeOffset.UtcNow;
        var issued = scenario == "expired" ? now.AddMinutes(-2) : now;
        return new(Guid.NewGuid(), new(Guid.NewGuid(), 1, session.AccountId!.Value, session.DeviceId!, "reception_schedule"),
            session.SessionId!.Value, session.MfaVerifiedUtc!.Value, new string('A', 64), issued, issued.AddMinutes(2), false);
    }

    private static OfflineRecoveryChallenge[] ChangedRecoveryChallenges(OfflineRecoveryChallenge challenge) =>
    [
        challenge with { ChallengeId = Guid.NewGuid() }, challenge with { RecipientThumbprint = new string('B', 64) },
        challenge with { SessionId = Guid.NewGuid() }, challenge with { MfaVerifiedUtc = challenge.MfaVerifiedUtc.AddSeconds(-1) },
        challenge with { Binding = challenge.Binding with { RecordId = Guid.NewGuid() } },
        challenge with { Binding = challenge.Binding with { Version = 2 } },
        challenge with { Binding = challenge.Binding with { AccountId = Guid.NewGuid() } },
        challenge with { Binding = challenge.Binding with { DeviceId = "other" } },
        challenge with { Binding = challenge.Binding with { Partition = "clinical" } },
        challenge with { ExpiresUtc = challenge.ExpiresUtc.AddSeconds(1) }
    ];

    private static async Task InvalidateRecoverySessionAsync(ServiceProvider provider, OfflineRecoveryChallenge challenge, string scenario)
    {
        using var scope = provider.CreateScope();
        var devices = scope.ServiceProvider.GetRequiredService<IDeviceStore>();
        if (scenario == "revoked")
            await scope.ServiceProvider.GetRequiredService<ISessionStore>().RevokeByIdAsync(challenge.SessionId, DateTimeOffset.UtcNow, CancellationToken.None);
        if (scenario == "blocked") await devices.SetBlockedAsync(challenge.Binding.DeviceId, true, CancellationToken.None);
        if (scenario == "rotated")
            await devices.ReactivateWithNewCredentialAsync(challenge.Binding.DeviceId, "synthetic-rotated-hash", DateTimeOffset.UtcNow, CancellationToken.None);
    }

    private static async Task<bool> ConsumeAuditThenFailAsync(IServiceScope scope, OfflineRecoveryChallenge challenge, CancellationToken ct)
    {
        Assert.True(await RecoveryStore(scope).TryConsumeAsync(challenge, ct));
        var entry = new ActivityAuditEntry(Guid.NewGuid(), DateTimeOffset.UtcNow, challenge.Binding.AccountId,
            challenge.Binding.AccountId, "offline_recovery.consume", "recovery_challenge", challenge.ChallengeId.ToString(), "reserved");
        await scope.ServiceProvider.GetRequiredService<IActivityAuditStore>().AppendAsync(entry, ct);
        throw new InvalidOperationException("Synthetic later transaction failure.");
    }

    private static async Task<bool> ConsumeRecoveryAsync(ServiceProvider provider, OfflineRecoveryChallenge expected)
    {
        using var scope = provider.CreateScope();
        return await Transaction(scope).ExecuteAsync(ct => RecoveryStore(scope).TryConsumeAsync(expected, ct), CancellationToken.None);
    }

    private static async Task<OfflineRecoveryChallenge?> ReadRecoveryAsync(ServiceProvider provider, Guid challengeId)
    {
        using var scope = provider.CreateScope();
        return await Transaction(scope).ExecuteAsync(ct => RecoveryStore(scope).FindAsync(challengeId, ct), CancellationToken.None);
    }

    private static IOfflineRecoveryChallengeStore RecoveryStore(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IOfflineRecoveryChallengeStore>();
}

using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Fact]
    public async Task RecoveryCodeLoginRequiresSeparateTotpForPersistedChallengeAndPreventsReplay()
    {
        using var provider = BuildProvider();
        var fixture = await SeedRecoveryStepUpAsync(provider);
        var evidence = await VerifyRecoveryStepUpAsync(provider, fixture);
        Assert.NotNull(evidence);
        Assert.Equal(fixture.Challenge, evidence.Challenge);
        Assert.Equal(1, evidence.LiveBinding.DeviceCredentialVersion);
        Assert.Null(await VerifyRecoveryStepUpAsync(provider, fixture));
        await AssertPersistedStepUpAsync(provider, evidence);
        await AssertRecoveryStepUpAuditAsync(provider, fixture.Challenge);
    }

    [Fact]
    public async Task RecoveryStepUpAuditFailureReturnsNoEvidenceAndConsumedTotpCannotBeReused()
    {
        using var failing = BuildProvider(failFinalAuditAction: "offline_recovery.step_up");
        var fixture = await SeedRecoveryStepUpAsync(failing);
        await Assert.ThrowsAsync<InvalidOperationException>(() => VerifyRecoveryStepUpAsync(failing, fixture));
        using var retry = BuildProvider();
        Assert.Null(await VerifyRecoveryStepUpAsync(retry, fixture));
        Assert.False((await ReadRecoveryAsync(retry, fixture.Challenge.ChallengeId))!.IsConsumed);
        Assert.Null(await ReadPersistedStepUpAsync(retry, fixture.Challenge.ChallengeId));
    }

    [Fact]
    public async Task RecoveryStepUpStoreRejectsMismatchedStampAndCredentialBeforeRecordingGenuineEvidence()
    {
        using var provider = BuildProvider();
        var fixture = await SeedRecoveryStepUpAsync(provider);
        await AssertIncorrectEvidenceRejectedAsync(provider, fixture);
        Assert.Null(await ReadPersistedStepUpAsync(provider, fixture.Challenge.ChallengeId));
        Assert.NotNull(await VerifyRecoveryStepUpAsync(provider, fixture));
    }

    private static async Task AssertIncorrectEvidenceRejectedAsync(ServiceProvider provider, RecoveryStepUpFixture fixture)
    {
        using var scope = provider.CreateScope();
        var session = await scope.ServiceProvider.GetRequiredService<IAccessAuthenticationPort>().ValidateSessionAsync(fixture.Token, CancellationToken.None);
        var now = DateTimeOffset.UtcNow;
        var evidence = new OfflineRecoveryStepUpEvidence(Guid.NewGuid(), fixture.Challenge,
            new(fixture.Challenge.SessionId, 99, new string('A', 64)), now, now.AddSeconds(30));
        var store = RecoveryStore(scope);
        Assert.False(await Transaction(scope).ExecuteAsync(ct => store.TryRecordStepUpAsync(evidence, session, ct), CancellationToken.None));
        Assert.False(await Transaction(scope).ExecuteAsync(ct => store.TryRecordStepUpAsync(evidence with { LiveBinding = evidence.LiveBinding with { DeviceCredentialVersion = 1 } }, session, ct), CancellationToken.None));
    }

    private static async Task<OfflineRecoveryStepUpEvidence?> ReadPersistedStepUpAsync(ServiceProvider provider, Guid challengeId)
    {
        using var scope = provider.CreateScope();
        return await Transaction(scope).ExecuteAsync(ct => RecoveryStore(scope).FindStepUpAsync(challengeId, ct), CancellationToken.None);
    }

    private static async Task AssertPersistedStepUpAsync(ServiceProvider provider, OfflineRecoveryStepUpEvidence evidence)
    {
        var persisted = await ReadPersistedStepUpAsync(provider, evidence.Challenge.ChallengeId);
        Assert.NotNull(persisted);
        Assert.Equal(evidence.EvidenceId, persisted.EvidenceId);
        Assert.Equal(evidence.Challenge, persisted.Challenge);
        Assert.Equal(evidence.LiveBinding, persisted.LiveBinding);
        Assert.Equal(evidence.VerifiedUtc.ToUnixTimeMilliseconds(), persisted.VerifiedUtc.ToUnixTimeMilliseconds());
        Assert.Equal(evidence.ExpiresUtc.ToUnixTimeMilliseconds(), persisted.ExpiresUtc.ToUnixTimeMilliseconds());
    }

    private static async Task<RecoveryStepUpFixture> SeedRecoveryStepUpAsync(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var password = "Synthetic!" + Guid.NewGuid().ToString("N");
        var setup = await BootstrapRecoveryOwnerAsync(scope, password);
        var auth = scope.ServiceProvider.GetRequiredService<IAccessAuthenticationPort>();
        var login = await LoginRecoveryOwnerAsync(auth, setup, password);
        var challenge = await PersistRecoveryStepUpChallengeAsync(scope, auth, login.SessionToken!);
        var code = scope.ServiceProvider.GetRequiredService<ITotpCodeProvider>().GenerateCode(setup.Owner.TotpSecretBase32, DateTimeOffset.UtcNow);
        return new(login.SessionToken!, challenge, code);
    }

    private static Task<BootstrapCompletedDto> BootstrapRecoveryOwnerAsync(IServiceScope scope, string password)
    {
        var token = Guid.NewGuid().ToString("N");
        var request = new BootstrapOwnerRequest(token, "recovery.owner", "Synthetic Recovery Owner", password, "desk-recovery-01", "Synthetic Recovery Desk");
        return scope.ServiceProvider.GetRequiredService<IStaffAccountManagementPort>().BootstrapInitialOwnerAsync(request, token, CancellationToken.None);
    }

    private static async Task<LoginResultDto> LoginRecoveryOwnerAsync(IAccessAuthenticationPort auth, BootstrapCompletedDto setup, string password)
    {
        var request = new LoginRequest(setup.Owner.Username, password, setup.Owner.RecoveryCodes.First(), setup.InitialDevice.DeviceId,
            setup.InitialDevice.DeviceCredential, IsRecoveryCode: true);
        var result = await auth.LoginAsync(request, null, CancellationToken.None);
        Assert.True(result.Succeeded);
        return result;
    }

    private static async Task<OfflineRecoveryChallenge> PersistRecoveryStepUpChallengeAsync(IServiceScope scope, IAccessAuthenticationPort auth, string token)
    {
        var session = await auth.ValidateSessionAsync(token, CancellationToken.None);
        Assert.True(session.IsValid);
        var challenge = BuildRecoveryChallenge(session, "valid");
        return await Transaction(scope).ExecuteAsync(async ct =>
        {
            Assert.True(await RecoveryStore(scope).TryCreateAsync(challenge, ct));
            return (await RecoveryStore(scope).FindAsync(challenge.ChallengeId, ct))!;
        }, CancellationToken.None);
    }

    private static async Task<OfflineRecoveryStepUpEvidence?> VerifyRecoveryStepUpAsync(ServiceProvider provider, RecoveryStepUpFixture fixture)
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IOfflineRecoveryStepUpVerifier>()
            .VerifyAsync(fixture.Token, fixture.Challenge.ChallengeId, fixture.Code, CancellationToken.None);
    }

    private static async Task AssertRecoveryStepUpAuditAsync(ServiceProvider provider, OfflineRecoveryChallenge challenge)
    {
        using var scope = provider.CreateScope();
        var entries = await scope.ServiceProvider.GetRequiredService<IActivityAuditStore>().ListRecentAsync(100, CancellationToken.None);
        Assert.Single(entries, entry => entry.Action == "offline_recovery.step_up" && entry.ResourceId == challenge.ChallengeId.ToString("D") &&
            entry.Outcome == "verified");
        Assert.Contains(entries, entry => entry.Action == "offline_recovery.step_up" && entry.Outcome == "denied");
    }

    private sealed record RecoveryStepUpFixture(string Token, OfflineRecoveryChallenge Challenge, string Code)
    {
        public override string ToString() => "RecoveryStepUpFixture { [REDACTED] }";
    }
}

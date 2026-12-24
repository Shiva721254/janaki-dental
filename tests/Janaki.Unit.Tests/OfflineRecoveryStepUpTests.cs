using Janaki.Contracts;
using Janaki.Infrastructure;
using Janaki.Modules.Access;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class OfflineRecoveryStepUpTests
{
    [Fact]
    public async Task LoginTotpCannotBeReusedAndFreshChallengeBoundTotpCannotReplay()
    {
        using var harness = new StepUpHarness();
        var login = await harness.LoginAsync(useRecoveryCode: false);
        Assert.Null(await harness.VerifyAsync(login.Token, login.LoginFactor));
        var code = harness.NextTotp(login.TotpSeed);
        var evidence = await harness.VerifyAsync(login.Token, code);
        Assert.NotNull(evidence);
        Assert.Equal(harness.Challenges.Challenge, evidence.Challenge);
        Assert.Equal(1, evidence.LiveBinding.DeviceCredentialVersion);
        Assert.Equal(evidence, harness.Challenges.Evidence);
        Assert.Null(await harness.VerifyAsync(login.Token, code));
    }

    [Fact]
    public async Task RecoveryCodeLoginDoesNotProveFreshTotpStepUp()
    {
        using var harness = new StepUpHarness();
        var login = await harness.LoginAsync(useRecoveryCode: true);
        Assert.Null(await harness.VerifyAsync(login.Token, login.LoginFactor));
        Assert.NotNull(await harness.VerifyAsync(login.Token, harness.NextTotp(login.TotpSeed)));
    }

    [Fact]
    public async Task AlteredChallengeDeniedBeforeTotpIsConsumed()
    {
        using var harness = new StepUpHarness();
        var login = await harness.LoginAsync(useRecoveryCode: false);
        var original = harness.Challenges.Challenge!;
        harness.Challenges.Challenge = original with { Binding = original.Binding with { DeviceId = "other-desk" } };
        var code = harness.NextTotp(login.TotpSeed);
        Assert.Null(await harness.VerifyAsync(login.Token, code));
        harness.Challenges.Challenge = original;
        Assert.NotNull(await harness.VerifyAsync(login.Token, code));
    }

    [Fact]
    public async Task ChallengeChangedDuringVerificationFailsClosedAndTotpRemainsConsumed()
    {
        using var harness = new StepUpHarness();
        var login = await harness.LoginAsync(useRecoveryCode: false);
        var original = harness.Challenges.Challenge!;
        harness.Challenges.ReplaceAfterRead = original with { RecipientThumbprint = new string('B', 64) };
        var code = harness.NextTotp(login.TotpSeed);
        Assert.Null(await harness.VerifyAsync(login.Token, code));
        harness.Challenges.Challenge = original;
        Assert.Null(await harness.VerifyAsync(login.Token, code));
    }

    [Fact]
    public async Task BlockedDeviceAndExpiredChallengeDenyStepUp()
    {
        using var harness = new StepUpHarness();
        var login = await harness.LoginAsync(useRecoveryCode: false);
        var original = harness.Challenges.Challenge!;
        harness.Challenges.Challenge = original with { ExpiresUtc = harness.Clock.UtcNow };
        Assert.Null(await harness.VerifyAsync(login.Token, harness.NextTotp(login.TotpSeed)));
        harness.Challenges.Challenge = original;
        await harness.BlockDeviceAsync(login.DeviceId);
        Assert.Null(await harness.VerifyAsync(login.Token, harness.NextTotp(login.TotpSeed)));
    }

    [Fact]
    public async Task EscrowProviderIsUnavailableEvenWithSyntheticAccessFallback()
    {
        using var harness = new StepUpHarness();
        var provider = harness.Provider.GetRequiredService<IOfflineRecoveryEscrowProvider>();
        await Assert.ThrowsAsync<OfflineRecoveryProviderUnavailableException>(() => provider.GetEnrollmentWrappingKeyAsync(CancellationToken.None));
        var challenge = BuildSyntheticChallenge();
        var request = new OfflineRecoveryRewrapRequest(Guid.NewGuid(), challenge,
            new(challenge.Binding, "synthetic-provider", "candidate", "opaque-synthetic-envelope"), new(challenge.RecipientThumbprint, "synthetic-public-material"));
        await Assert.ThrowsAsync<OfflineRecoveryProviderUnavailableException>(() => provider.RewrapAsync(request, CancellationToken.None));
        Assert.DoesNotContain("opaque-synthetic-envelope", request.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RecordedChallengeCannotCreateSecondEvidenceWithFreshTotp()
    {
        using var harness = new StepUpHarness();
        var login = await harness.LoginAsync(useRecoveryCode: true);
        var evidence = await harness.VerifyAsync(login.Token, harness.NextTotp(login.TotpSeed));
        Assert.NotNull(evidence);
        var next = harness.NextTotp(login.TotpSeed);
        Assert.Null(await harness.VerifyAsync(login.Token, next));
        harness.Challenges.Challenge = harness.Challenges.Challenge! with { ChallengeId = Guid.NewGuid() };
        Assert.NotNull(await harness.VerifyAsync(login.Token, next));
    }

    [Fact]
    public async Task EvidencePersistenceFailureDoesNotReturnProofOrUnconsumeTotp()
    {
        using var harness = new StepUpHarness();
        var login = await harness.LoginAsync(useRecoveryCode: true);
        harness.Challenges.RejectEvidence = true;
        var code = harness.NextTotp(login.TotpSeed);
        Assert.Null(await harness.VerifyAsync(login.Token, code));
        Assert.Null(harness.Challenges.Evidence);
        harness.Challenges.RejectEvidence = false;
        Assert.Null(await harness.VerifyAsync(login.Token, code));
    }

    private static OfflineRecoveryChallenge BuildSyntheticChallenge()
    {
        var now = DateTimeOffset.UtcNow;
        return new(Guid.NewGuid(), new(Guid.NewGuid(), 1, Guid.NewGuid(), "desk-01", "reception_schedule"),
            Guid.NewGuid(), now, new string('A', 64), now, now.AddMinutes(2), false);
    }

    private sealed class StepUpHarness : IDisposable
    {
        public StepUpClock Clock { get; } = new();
        public SyntheticChallengeStore Challenges { get; } = new();
        public ServiceProvider Provider { get; }
        private IAccessAuthenticationPort Auth => Provider.GetRequiredService<IAccessAuthenticationPort>();
        private string Password { get; } = "Synthetic!" + Guid.NewGuid().ToString("N");

        public StepUpHarness()
        {
            var services = new ServiceCollection();
            services.AddJanakiInfrastructure(allowInMemoryFallback: true);
            services.AddAccessModule();
            services.AddSingleton<IClinicClock>(Clock);
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
            services.AddSingleton<IOfflineRecoveryChallengeStore>(Challenges);
            services.AddSingleton<IClinicTransactionScope>(new InlineStepUpTransaction());
            Provider = services.BuildServiceProvider();
        }

        public async Task<SyntheticLogin> LoginAsync(bool useRecoveryCode)
        {
            var setup = await BootstrapAsync();
            var factor = useRecoveryCode ? setup.Owner.RecoveryCodes.First() : NextTotp(setup.Owner.TotpSecretBase32);
            var request = new LoginRequest(setup.Owner.Username, Password, factor, setup.InitialDevice.DeviceId,
                setup.InitialDevice.DeviceCredential, IsRecoveryCode: useRecoveryCode);
            var login = await Auth.LoginAsync(request, null, CancellationToken.None);
            Assert.True(login.Succeeded);
            await SeedChallengeAsync(login.SessionToken!);
            return new(login.SessionToken!, setup.Owner.TotpSecretBase32, factor, setup.InitialDevice.DeviceId);
        }

        private async Task<BootstrapCompletedDto> BootstrapAsync()
        {
            var token = Guid.NewGuid().ToString("N");
            var request = new BootstrapOwnerRequest(token, "recovery.owner", "Synthetic Owner", Password, "desk-01", "Synthetic Device");
            return await Provider.GetRequiredService<IStaffAccountManagementPort>().BootstrapInitialOwnerAsync(request, token, CancellationToken.None);
        }

        private async Task SeedChallengeAsync(string token)
        {
            var session = await Auth.ValidateSessionAsync(token, CancellationToken.None);
            Assert.True(session.IsValid);
            var binding = new OfflineRecoveryBinding(Guid.NewGuid(), 1, session.AccountId!.Value, session.DeviceId!, "reception_schedule");
            Challenges.Challenge = new(Guid.NewGuid(), binding, session.SessionId!.Value, session.MfaVerifiedUtc!.Value,
                new string('A', 64), Clock.UtcNow, Clock.UtcNow.AddMinutes(2), false);
        }

        public string NextTotp(string seed)
        {
            Clock.Advance(TimeSpan.FromSeconds(35));
            return Provider.GetRequiredService<ITotpCodeProvider>().GenerateCode(seed, Clock.UtcNow);
        }

        public Task<OfflineRecoveryStepUpEvidence?> VerifyAsync(string token, string code) =>
            Provider.GetRequiredService<IOfflineRecoveryStepUpVerifier>().VerifyAsync(token, Challenges.Challenge!.ChallengeId, code, CancellationToken.None);

        public Task BlockDeviceAsync(string deviceId) =>
            Provider.GetRequiredService<IDeviceStore>().SetBlockedAsync(deviceId, true, CancellationToken.None);

        public void Dispose() => Provider.Dispose();
    }

    private sealed record SyntheticLogin(string Token, string TotpSeed, string LoginFactor, string DeviceId)
    {
        public override string ToString() => "SyntheticLogin { [REDACTED] }";
    }

    private sealed class SyntheticChallengeStore : IOfflineRecoveryChallengeStore
    {
        public OfflineRecoveryChallenge? Challenge { get; set; }
        public OfflineRecoveryChallenge? ReplaceAfterRead { get; set; }
        public OfflineRecoveryStepUpEvidence? Evidence { get; private set; }
        public bool RejectEvidence { get; set; }

        public Task<OfflineRecoveryStepUpEvidence?> FindStepUpAsync(Guid challengeId, CancellationToken ct) =>
            Task.FromResult(Evidence?.Challenge.ChallengeId == challengeId ? Evidence : null);

        public Task<bool> TryRecordStepUpAsync(OfflineRecoveryStepUpEvidence evidence, SessionValidationResult verifiedSession, CancellationToken ct)
        {
            if (RejectEvidence || Evidence?.Challenge.ChallengeId == evidence.Challenge.ChallengeId) return Task.FromResult(false);
            Evidence = evidence;
            return Task.FromResult(true);
        }

        public Task<OfflineRecoveryChallenge?> FindAsync(Guid challengeId, CancellationToken ct)
        {
            var result = Challenge?.ChallengeId == challengeId ? Challenge : null;
            if (ReplaceAfterRead is not null) Challenge = ReplaceAfterRead;
            ReplaceAfterRead = null;
            return Task.FromResult(result);
        }

        public Task<bool> TryCreateAsync(OfflineRecoveryChallenge challenge, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> TryConsumeAsync(OfflineRecoveryChallenge expected, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class StepUpClock : IClinicClock
    {
        public DateTimeOffset UtcNow { get; private set; } = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);
        public string ClinicTimeZoneId => "Asia/Kathmandu";
        public void Advance(TimeSpan delta) => UtcNow = UtcNow.Add(delta);
        public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) => utcInstant.ToOffset(TimeSpan.FromMinutes(345));
    }

    private sealed class InlineStepUpTransaction : IClinicTransactionScope
    {
        public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken) => operation(cancellationToken);
    }
}

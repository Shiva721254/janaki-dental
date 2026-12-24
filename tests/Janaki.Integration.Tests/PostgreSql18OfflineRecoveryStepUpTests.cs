using System.Security.Cryptography;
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

    [Fact]
    public async Task CandidateReservationRejectsWrongRecipientAndAllowsOneConcurrentWinner()
    {
        using var provider = BuildProvider();
        var recipient = GenerateReservationRecipient();
        var fixture = await SeedRecoveryStepUpAsync(provider, recipient);
        Assert.NotNull(await VerifyRecoveryStepUpAsync(provider, fixture));
        Assert.Null(await ReserveCandidateAsync(provider, fixture, GenerateReservationRecipient()));
        var results = await Task.WhenAll(ReserveCandidateAsync(provider, fixture, recipient), ReserveCandidateAsync(provider, fixture, recipient));
        var winner = Assert.Single(results, result => result.HasValue);
        Assert.Equal(winner, (await ReadCandidateReservationAsync(provider, fixture.Challenge.ChallengeId))!.ReservationId);
        Assert.True((await ReadRecoveryAsync(provider, fixture.Challenge.ChallengeId))!.IsConsumed);
    }

    [Fact]
    public async Task CandidateReservationAuditFailureRollsBackReservationAndConsumption()
    {
        using var failing = BuildProvider(failFinalAuditAction: "offline_recovery.candidate_reservation");
        var recipient = GenerateReservationRecipient();
        var fixture = await SeedRecoveryStepUpAsync(failing, recipient);
        Assert.NotNull(await VerifyRecoveryStepUpAsync(failing, fixture));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ReserveCandidateAsync(failing, fixture, recipient));
        using var retry = BuildProvider();
        Assert.Null(await ReadCandidateReservationAsync(retry, fixture.Challenge.ChallengeId));
        Assert.False((await ReadRecoveryAsync(retry, fixture.Challenge.ChallengeId))!.IsConsumed);
        Assert.NotNull(await ReserveCandidateAsync(retry, fixture, recipient));
    }

    [Fact]
    public async Task CandidateReservationRequiresPersistedEvidenceAndRejectsLegacyConsumption()
    {
        using var provider = BuildProvider();
        var recipient = GenerateReservationRecipient();
        var fixture = await SeedRecoveryStepUpAsync(provider, recipient);
        Assert.Null(await ReserveCandidateAsync(provider, fixture, recipient));
        Assert.NotNull(await VerifyRecoveryStepUpAsync(provider, fixture));
        Assert.True(await ConsumeRecoveryAsync(provider, fixture.Challenge));
        Assert.Null(await ReserveCandidateAsync(provider, fixture, recipient));
        Assert.Null(await ReadCandidateReservationAsync(provider, fixture.Challenge.ChallengeId));
    }

    [Fact]
    public async Task CandidateReservationDeniesMissingIntentEvenWithMatchingFreshEvidence()
    {
        using var provider = BuildProvider();
        var recipient = GenerateReservationRecipient();
        var fixture = await SeedRecoveryStepUpAsync(provider, recipient, createIntent: false);
        Assert.NotNull(await VerifyRecoveryStepUpAsync(provider, fixture));
        Assert.Null(await ReserveCandidateAsync(provider, fixture, recipient));
        Assert.False((await ReadRecoveryAsync(provider, fixture.Challenge.ChallengeId))!.IsConsumed);
    }

    private static string GenerateReservationRecipient()
    {
        using var recipient = RSA.Create(3072);
        return Convert.ToBase64String(recipient.ExportSubjectPublicKeyInfo());
    }

    private static async Task<Guid?> ReserveCandidateAsync(ServiceProvider provider, RecoveryStepUpFixture fixture, string recipient)
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IOfflineRecoveryCandidateReservationService>()
            .ReserveAsync(fixture.Token, fixture.Challenge.ChallengeId, recipient, CancellationToken.None);
    }

    private static async Task<OfflineRecoveryCandidateReservation?> ReadCandidateReservationAsync(ServiceProvider provider, Guid challengeId)
    {
        using var scope = provider.CreateScope();
        return await Transaction(scope).ExecuteAsync(ct => RecoveryStore(scope).FindReservationAsync(challengeId, ct), CancellationToken.None);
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

    private static async Task<RecoveryStepUpFixture> SeedRecoveryStepUpAsync(ServiceProvider provider, string? recipientSpki = null, bool createIntent = true)
    {
        using var scope = provider.CreateScope();
        var password = "Synthetic!" + Guid.NewGuid().ToString("N");
        var setup = await BootstrapRecoveryOwnerAsync(scope, password);
        var auth = scope.ServiceProvider.GetRequiredService<IAccessAuthenticationPort>();
        var login = await LoginRecoveryOwnerAsync(auth, setup, password);
        var challenge = await PersistRecoveryStepUpChallengeAsync(scope, auth, login.SessionToken!, recipientSpki, createIntent);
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

    private static async Task<OfflineRecoveryChallenge> PersistRecoveryStepUpChallengeAsync(IServiceScope scope, IAccessAuthenticationPort auth, string token, string? recipientSpki, bool createIntent)
    {
        var session = await auth.ValidateSessionAsync(token, CancellationToken.None);
        Assert.True(session.IsValid);
        var challenge = await BuildStepUpChallengeAsync(scope, session, token, recipientSpki, createIntent);
        return await Transaction(scope).ExecuteAsync(async ct =>
        {
            Assert.True(await RecoveryStore(scope).TryCreateAsync(challenge, ct));
            return (await RecoveryStore(scope).FindAsync(challenge.ChallengeId, ct))!;
        }, CancellationToken.None);
    }

    private static async Task<OfflineRecoveryChallenge> BuildStepUpChallengeAsync(IServiceScope scope, SessionValidationResult session, string token, string? recipientSpki, bool createIntent)
    {
        if (recipientSpki is null) return BuildRecoveryChallenge(session, "valid");
        if (!createIntent) return BuildRecoveryChallenge(session, "valid") with { RecipientThumbprint = Convert.ToHexString(SHA256.HashData(Convert.FromBase64String(recipientSpki))) };
        var intent = await scope.ServiceProvider.GetRequiredService<IOfflineRecoveryEnrollmentIntentService>().CreateAsync(token, "reception_schedule", CancellationToken.None);
        Assert.True(intent.Created);
        var challenge = BuildRecoveryChallenge(session, "valid");
        return challenge with { Binding = challenge.Binding with { RecordId = intent.IntentId!.Value }, RecipientThumbprint = Convert.ToHexString(SHA256.HashData(Convert.FromBase64String(recipientSpki))) };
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

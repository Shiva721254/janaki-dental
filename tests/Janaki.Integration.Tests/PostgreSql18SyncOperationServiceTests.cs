using System.Security.Cryptography;
using System.Text;
using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    private sealed record SyncTestIdentity(Guid Account, string Device, string Token);

    [Fact]
    public async Task SyncServicePersistsSignedReceiptAndRejectsChangedPayloadAndRevokedDevice()
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider(keyProvider: key);
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var request = new SyncOperationRequest(Guid.NewGuid(), identity.Account, identity.Device, new SyncPatientCreate(SyncPatientRequest()));
        await AssertExactSyncReplayAsync(scope, identity, request, key);
        await AssertSyncDenialsAsync(scope, identity, request);
    }

    private static async Task AssertExactSyncReplayAsync(IServiceScope scope, SyncTestIdentity identity, SyncOperationRequest request, SyntheticSyncKey key)
    {
        var service = scope.ServiceProvider.GetRequiredService<ISyncOperationService>();
        var first = await service.ProcessAsync(identity.Token, request, CancellationToken.None);
        Assert.Equal("receipt", first.Status);
        Assert.NotNull(first.Receipt);
        Assert.True(key.Verify(first.Receipt));
        Assert.Equal(first, await service.ProcessAsync(identity.Token, request, CancellationToken.None));
        Assert.Equal(1, key.SignCount);
    }

    private static async Task AssertSyncDenialsAsync(IServiceScope scope, SyncTestIdentity identity, SyncOperationRequest request)
    {
        var service = scope.ServiceProvider.GetRequiredService<ISyncOperationService>();
        var create = ((SyncPatientCreate)request.Mutation).Request;
        var changed = request with { Mutation = new SyncPatientCreate(create with { ConfirmDuplicate = true }) };
        Assert.Equal(new("payload_hash_mismatch"), await service.ProcessAsync(identity.Token, changed, CancellationToken.None));
        Assert.Equal(new("denied"), await service.ProcessAsync(identity.Token, request with { AuthorAccountId = Guid.NewGuid() }, CancellationToken.None));
        Assert.Equal(new("denied"), await service.ProcessAsync(identity.Token, request with { DeviceId = "different-device" }, CancellationToken.None));
        await scope.ServiceProvider.GetRequiredService<IDeviceStore>().SetBlockedAsync(identity.Device, true, CancellationToken.None);
        Assert.Equal(new("denied"), await service.ProcessAsync(identity.Token, request, CancellationToken.None));
    }

    [Fact]
    public async Task ReauthenticatedActorWithReducedRoleCannotReplayEarlierReceipt()
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider(keyProvider: key);
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var request = new SyncOperationRequest(Guid.NewGuid(), identity.Account, identity.Device, new SyncPatientCreate(SyncPatientRequest()));
        await AssertExactSyncReplayAsync(scope, identity, request, key);
        var newToken = await ReduceRoleAndReauthenticateAsync(scope.ServiceProvider, identity);
        Assert.Equal(new("denied"), await scope.ServiceProvider.GetRequiredService<ISyncOperationService>().ProcessAsync(newToken, request, CancellationToken.None));
    }

    private static async Task<string> ReduceRoleAndReauthenticateAsync(IServiceProvider provider, SyncTestIdentity identity)
    {
        var store = provider.GetRequiredService<IStaffAccountStore>();
        var now = provider.GetRequiredService<IClinicClock>().UtcNow;
        await store.ReplaceRolesAsync(identity.Account, [ClinicRole.Dentist], Guid.NewGuid().ToString("D"), now, CancellationToken.None);
        var account = await store.FindByIdAsync(identity.Account, CancellationToken.None);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await CreateSyncSessionAsync(provider, account!, identity.Device, token, now);
        return token;
    }

    [Fact]
    public async Task SyncServiceFailsClosedWithoutSigningProviderAndRollsBackPatient()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var patient = SyncPatientRequest();
        var request = new SyncOperationRequest(Guid.NewGuid(), identity.Account, identity.Device, new SyncPatientCreate(patient));
        var service = scope.ServiceProvider.GetRequiredService<ISyncOperationService>();
        await Assert.ThrowsAsync<SyncReceiptProviderUnavailableException>(() => service.ProcessAsync(identity.Token, request, CancellationToken.None));
        Assert.Null(await scope.ServiceProvider.GetRequiredService<IPatientRepository>().FindAsync(patient.PatientId, CancellationToken.None));
    }

    [Fact]
    public async Task FinalSyncAuditFailureRollsBackBusinessMutationAndSignedReceipt()
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider(keyProvider: key, failFinalAuditAction: "sync.operation");
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var request = new SyncOperationRequest(Guid.NewGuid(), identity.Account, identity.Device, new SyncPatientCreate(SyncPatientRequest()));
        var service = scope.ServiceProvider.GetRequiredService<ISyncOperationService>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ProcessAsync(identity.Token, request, CancellationToken.None));
        Assert.Equal(1, key.SignCount);
        await AssertNoSyncWriteAsync(scope, request);
    }

    private static async Task AssertNoSyncWriteAsync(IServiceScope scope, SyncOperationRequest request)
    {
        Assert.Null(await scope.ServiceProvider.GetRequiredService<IPatientRepository>().FindAsync(request.Mutation.ResourceId, CancellationToken.None));
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<IActivityAuditStore>().ListRecentAsync(20, CancellationToken.None));
        var hash = await PrepareFingerprintAsync(scope, request.AuthorAccountId, request.Mutation);
        var binding = new SyncOperationBinding(request.OperationId, request.AuthorAccountId, request.DeviceId, hash);
        var result = await Transaction(scope).ExecuteAsync(ct => SyncStore(scope).ReadForReplayAsync(binding, ct), CancellationToken.None);
        Assert.Equal(SyncReplayStatus.Missing, result.Status);
    }

    private sealed class FailingFinalAudit(IActivityAuditStore store, IClinicClock clock, string actionToFail) : IActivityAuditPort
    {
        public Task RecordAsync(Guid? actorAccountId, string action, string resourceType, string resourceId, string outcome, CancellationToken ct)
        {
            if (action == actionToFail) throw new InvalidOperationException("Synthetic final audit failure.");
            return store.AppendAsync(new ActivityAuditEntry(Guid.NewGuid(), clock.UtcNow, actorAccountId, actorAccountId,
                action, resourceType, resourceId, outcome), ct);
        }

        public Task<IReadOnlyList<ActivityAuditEntry>> GetRecentAsync(int limit, CancellationToken ct) => store.ListRecentAsync(limit, ct);
    }

    [Fact]
    public async Task SyncServiceDeniesCurrentReadOnlyRoleBeforeReplay()
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider(keyProvider: key);
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Dentist);
        var request = new SyncOperationRequest(Guid.NewGuid(), identity.Account, identity.Device, new SyncPatientCreate(SyncPatientRequest()));
        Assert.Equal(new("denied"), await scope.ServiceProvider.GetRequiredService<ISyncOperationService>().ProcessAsync(identity.Token, request, CancellationToken.None));
        Assert.Equal(0, key.SignCount);
    }

    private static async Task<SyncTestIdentity> SeedSyncIdentityAsync(IServiceProvider provider, ClinicRole role, int mfaOffsetMinutes = 0)
    {
        var id = await SeedAccountAsync(provider, role);
        var account = await provider.GetRequiredService<IStaffAccountStore>().FindByIdAsync(id, CancellationToken.None);
        var device = "synthetic-sync-" + Guid.NewGuid().ToString("N");
        var now = provider.GetRequiredService<IClinicClock>().UtcNow;
        Assert.True(await provider.GetRequiredService<IDeviceStore>().TryCreateAsync(new(device, "Synthetic Device", "synthetic-hash", 1, true, false, now), CancellationToken.None));
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await CreateSyncSessionAsync(provider, account!, device, token, now, now.AddMinutes(mfaOffsetMinutes));
        return new(id, device, token);
    }

    private static async Task CreateSyncSessionAsync(IServiceProvider provider, StaffAccountRecord account, string device, string token, DateTimeOffset now, DateTimeOffset? mfaVerifiedUtc = null)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        var record = new SessionRecord(Guid.NewGuid(), hash, account.AccountId, account.SecurityStamp, device, 1, now, now, now.AddHours(1), null, mfaVerifiedUtc ?? now);
        Assert.True(await provider.GetRequiredService<ISessionStore>().TryCreateIfAccountValidAsync(record, CancellationToken.None));
    }

    private sealed class SyntheticSyncKey : ISyncReceiptKeyProvider, ISyncReceiptSigningKey, IDisposable
    {
        private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        public SyncReceiptVerificationKey VerificationKey { get; }
        public int SignCount { get; private set; }

        public SyntheticSyncKey()
        {
            var point = _key.ExportParameters(false).Q;
            var now = DateTimeOffset.UtcNow;
            VerificationKey = new("synthetic-key", new("EC", "P-256", Encode(point.X!), Encode(point.Y!)), now.AddDays(-1), now.AddDays(1));
        }

        public Task<ISyncReceiptSigningKey> GetActiveAsync(CancellationToken cancellationToken) => Task.FromResult<ISyncReceiptSigningKey>(this);

        public Task<IReadOnlyList<SyncReceiptVerificationKey>> GetVerificationKeysAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SyncReceiptVerificationKey>>([VerificationKey]);

        public Task<byte[]> SignEs256Async(ReadOnlyMemory<byte> canonicalPayload, CancellationToken cancellationToken)
        {
            SignCount++;
            return Task.FromResult(_key.SignData(canonicalPayload.Span, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        }

        public bool Verify(SignedSyncReceipt receipt) => _key.VerifyData(Decode(receipt.Payload), Decode(receipt.Signature), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        private static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static byte[] Decode(string value)
        {
            var base64 = value.Replace('-', '+').Replace('_', '/');
            return Convert.FromBase64String(base64.PadRight((base64.Length + 3) / 4 * 4, '='));
        }

        public void Dispose() => _key.Dispose();
    }
}

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Janaki.Contracts;
using Janaki.Infrastructure.Security;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class SyncReceiptSignerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 5, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ReceiptUsesDeterministicSortedUtf8PayloadAndRawEs256Signature()
    {
        using var key = new TestSigningKey("key-1");
        var signer = CreateSigner(key);
        var content = Sample();
        var signed = await signer.SignAsync(content, CancellationToken.None);
        var payload = Decode(signed.Payload);
        Assert.Equal(ExpectedPayload(content), Encoding.UTF8.GetString(payload));
        Assert.Equal(64, Decode(signed.Signature).Length);
        Assert.True(Verify(key.VerificationKey, payload, Decode(signed.Signature)));
    }

    [Fact]
    public async Task ChangingAnySignedContentInvalidatesSignature()
    {
        using var key = new TestSigningKey("key-1");
        var content = Sample();
        var signed = await CreateSigner(key).SignAsync(content, CancellationToken.None);
        var tampered = Encoding.UTF8.GetBytes(ExpectedPayload(content).Replace("accepted", "conflict", StringComparison.Ordinal));
        Assert.False(Verify(key.VerificationKey, tampered, Decode(signed.Signature)));
        using var other = new TestSigningKey("key-2");
        Assert.False(Verify(other.VerificationKey, Decode(signed.Payload), Decode(signed.Signature)));
    }

    [Fact]
    public async Task LargeRowVersionPreservesExactDecimalStringAndConflictMayOmitVersion()
    {
        using var key = new TestSigningKey("key-1");
        var signer = CreateSigner(key);
        var accepted = await signer.SignAsync(Sample() with { ServerRowVersion = long.MaxValue }, CancellationToken.None);
        using var parsed = JsonDocument.Parse(Decode(accepted.Payload));
        Assert.Equal(long.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture), parsed.RootElement.GetProperty("server_row_version").GetString());
        var conflict = await signer.SignAsync(Sample() with { Outcome = SyncReceiptOutcome.Conflict, ServerRowVersion = null }, CancellationToken.None);
        using var conflictJson = JsonDocument.Parse(Decode(conflict.Payload));
        Assert.Equal(JsonValueKind.Null, conflictJson.RootElement.GetProperty("server_row_version").ValueKind);
    }

    [Fact]
    public async Task KeyRotationRetainsHistoricalVerificationKeyWithoutPrivateMaterial()
    {
        using var old = new TestSigningKey("key-1");
        using var current = new TestSigningKey("key-2");
        var provider = new TestKeyProvider(old, [old.VerificationKey, current.VerificationKey]);
        var signer = new SyncReceiptSigner(provider, new FixedClock());
        var before = await signer.SignAsync(Sample(), CancellationToken.None);
        provider.Active = current;
        var after = await signer.SignAsync(Sample(), CancellationToken.None);
        Assert.Equal(2, (await signer.GetVerificationKeysAsync(CancellationToken.None)).Count);
        Assert.True(Verify(old.VerificationKey, Decode(before.Payload), Decode(before.Signature)));
        Assert.True(Verify(current.VerificationKey, Decode(after.Payload), Decode(after.Signature)));
    }

    [Fact]
    public async Task UnpublishedOrDuplicateKeyIdsAreRejected()
    {
        using var key = new TestSigningKey("key-1");
        using var other = new TestSigningKey("key-2");
        var unpublished = new SyncReceiptSigner(new TestKeyProvider(key, [other.VerificationKey]), new FixedClock());
        await Assert.ThrowsAsync<InvalidOperationException>(() => unpublished.SignAsync(Sample(), CancellationToken.None));
        var ambiguous = new SyncReceiptSigner(new TestKeyProvider(key, [key.VerificationKey, key.VerificationKey]), new FixedClock());
        await Assert.ThrowsAsync<InvalidOperationException>(() => ambiguous.GetVerificationKeysAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ExpiredFutureAndInvalidCurveKeysAreRejected()
    {
        using var key = new TestSigningKey("key-1");
        var original = key.VerificationKey;
        key.VerificationKey = original with { ExpiresUtc = Now };
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSigner(key).SignAsync(Sample(), CancellationToken.None));
        key.VerificationKey = original with { NotBeforeUtc = Now.AddMinutes(1) };
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSigner(key).SignAsync(Sample(), CancellationToken.None));
        key.VerificationKey = original with { PublicJwk = original.PublicJwk with { Curve = "P-384" } };
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSigner(key).SignAsync(Sample(), CancellationToken.None));
    }

    [Fact]
    public async Task CorruptSigningProviderCannotIssueReceipt()
    {
        using var key = new TestSigningKey("key-1") { Corrupt = true };
        await Assert.ThrowsAsync<CryptographicException>(() => CreateSigner(key).SignAsync(Sample(), CancellationToken.None));
    }

    [Fact]
    public async Task RejectsInvalidContentAndFutureReceipt()
    {
        using var key = new TestSigningKey("key-1");
        var signer = CreateSigner(key);
        var content = Sample();
        await Assert.ThrowsAsync<ArgumentException>(() => signer.SignAsync(content with { OperationId = Guid.Empty }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => signer.SignAsync(content with { DeviceId = "bad\nvalue" }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => signer.SignAsync(content with { Outcome = "unknown" }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => signer.SignAsync(content with { ServerRowVersion = null }, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => signer.SignAsync(content with { OccurredUtc = Now.AddSeconds(1) }, CancellationToken.None));
    }

    private static SyncReceiptSigner CreateSigner(TestSigningKey key) => new(new TestKeyProvider(key, [key.VerificationKey]), new FixedClock());

    private static SyncReceiptContent Sample() => new(
        Guid.Parse("11111111-1111-1111-1111-111111111111"), Guid.Parse("22222222-2222-2222-2222-222222222222"),
        Guid.Parse("33333333-3333-3333-3333-333333333333"), "synthetic-device", SyncReceiptOutcome.Accepted, 2, Now);

    private static string ExpectedPayload(SyncReceiptContent content) =>
        $"{{\"actor_account_id\":\"{content.ActorAccountId:D}\",\"device_id\":\"synthetic-device\",\"key_id\":\"key-1\",\"occurred_utc\":\"2026-12-24T05:00:00.000000Z\",\"operation_id\":\"{content.OperationId:D}\",\"outcome\":\"accepted\",\"server_row_version\":\"2\",\"sync_receipt_id\":\"{content.SyncReceiptId:D}\"}}";

    private static bool Verify(SyncReceiptVerificationKey key, byte[] payload, byte[] signature)
    {
        using var verifier = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = Decode(key.PublicJwk.X), Y = Decode(key.PublicJwk.Y) }
        });
        return verifier.VerifyData(payload, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    private static byte[] Decode(string encoded)
    {
        var base64 = encoded.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(base64.PadRight((base64.Length + 3) / 4 * 4, '='));
    }

    private static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed class FixedClock : IClinicClock
    {
        public DateTimeOffset UtcNow => Now;
        public string ClinicTimeZoneId => "Asia/Kathmandu";
        public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) => utcInstant.ToOffset(TimeSpan.FromMinutes(345));
    }

    private sealed class TestKeyProvider(TestSigningKey active, IReadOnlyList<SyncReceiptVerificationKey> keys) : ISyncReceiptKeyProvider
    {
        public TestSigningKey Active { get; set; } = active;
        public Task<ISyncReceiptSigningKey> GetActiveAsync(CancellationToken cancellationToken) => Task.FromResult<ISyncReceiptSigningKey>(Active);
        public Task<IReadOnlyList<SyncReceiptVerificationKey>> GetVerificationKeysAsync(CancellationToken cancellationToken) => Task.FromResult(keys);
    }

    private sealed class TestSigningKey : ISyncReceiptSigningKey, IDisposable
    {
        private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        public SyncReceiptVerificationKey VerificationKey { get; set; }
        public bool Corrupt { get; init; }

        public TestSigningKey(string id)
        {
            var point = _key.ExportParameters(false).Q;
            VerificationKey = new(id, new("EC", "P-256", Encode(point.X!), Encode(point.Y!)), Now.AddDays(-1), Now.AddDays(1));
        }

        public Task<byte[]> SignEs256Async(ReadOnlyMemory<byte> canonicalPayload, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Corrupt ? new byte[64] : _key.SignData(canonicalPayload.Span, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        }

        public void Dispose() => _key.Dispose();
    }
}

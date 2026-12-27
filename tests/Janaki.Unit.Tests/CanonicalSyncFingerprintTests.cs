using System.Security.Cryptography;
using System.Text;
using Janaki.Contracts;
using Janaki.Infrastructure.Security;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class CanonicalSyncFingerprintTests
{
    private static readonly CanonicalSyncFingerprint Fingerprint = new();

    [Fact]
    public void SortingAndUnicodeNormalizationProduceIdenticalFingerprint()
    {
        var first = Sample(new Dictionary<string, string?> { ["phone"] = "9801234567", ["full_name"] = "Café Synthetic" });
        var second = Sample(new Dictionary<string, string?> { ["full_name"] = "Cafe\u0301 Synthetic", ["phone"] = "9801234567" });
        Assert.Equal(Fingerprint.Compute(first), Fingerprint.Compute(second));
    }

    [Fact]
    public void FingerprintMatchesCanonicalUtf8Sha256Vector()
    {
        var operation = Sample(new Dictionary<string, string?> { ["phone"] = null, ["full_name"] = "Synthetic" });
        var json = $"{{\"actor_account_id\":\"{operation.ActorAccountId:D}\",\"expected_row_version\":\"2\",\"operation_type\":\"patient.update\",\"payload\":{{\"full_name\":\"Synthetic\",\"phone\":null}},\"resource_id\":\"{operation.ResourceId:D}\"}}";
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(json)), Fingerprint.Compute(operation));
    }

    [Fact]
    public void AllRequiredBindingsAffectHash()
    {
        var operation = Sample(new Dictionary<string, string?> { ["full_name"] = "Synthetic" });
        var baseline = Fingerprint.Compute(operation);
        AssertDifferent(baseline, operation with { ActorAccountId = Guid.NewGuid() });
        AssertDifferent(baseline, operation with { ResourceId = Guid.NewGuid() });
        AssertDifferent(baseline, operation with { ExpectedRowVersion = 3 });
        AssertDifferent(baseline, operation with { OperationType = "patient.create" });
        AssertDifferent(baseline, operation with { NormalizedPayloadFields = new Dictionary<string, string?> { ["full_name"] = "Changed" } });
    }

    [Fact]
    public void NullEmptyAndExactDecimalStringsAreNotSilentlyCoerced()
    {
        var baseline = Sample(new Dictionary<string, string?> { ["value"] = null });
        AssertDifferent(Fingerprint.Compute(baseline), baseline with { NormalizedPayloadFields = new Dictionary<string, string?> { ["value"] = "" } });
        var exact = Sample(new Dictionary<string, string?> { ["fee"] = "100.20" });
        AssertDifferent(Fingerprint.Compute(exact), exact with { NormalizedPayloadFields = new Dictionary<string, string?> { ["fee"] = "100.2" } });
    }

    [Fact]
    public void InvalidOperationIdentityVersionOrFieldIsRejected()
    {
        var operation = Sample(new Dictionary<string, string?> { ["value"] = "synthetic" });
        Assert.Throws<ArgumentException>(() => Fingerprint.Compute(operation with { ActorAccountId = Guid.Empty }));
        Assert.Throws<ArgumentException>(() => Fingerprint.Compute(operation with { ExpectedRowVersion = -1 }));
        Assert.Throws<ArgumentException>(() => Fingerprint.Compute(operation with { OperationType = "PATIENT.UPDATE" }));
        Assert.Throws<ArgumentException>(() => Fingerprint.Compute(operation with { NormalizedPayloadFields = new Dictionary<string, string?> { ["NotCanonical"] = "synthetic" } }));
    }

    [Fact]
    public void FingerprintContractStringRedactsDemographics()
    {
        var operation = Sample(new Dictionary<string, string?> { ["full_name"] = "Synthetic Patient Secret" });
        Assert.DoesNotContain("Synthetic Patient Secret", operation.ToString(), StringComparison.Ordinal);
    }

    private static void AssertDifferent(byte[] baseline, CanonicalSyncOperation changed) =>
        Assert.False(CryptographicOperations.FixedTimeEquals(baseline, Fingerprint.Compute(changed)));

    private static CanonicalSyncOperation Sample(IReadOnlyDictionary<string, string?> fields) =>
        new("patient.update", Guid.Parse("11111111-1111-1111-1111-111111111111"), 2,
            Guid.Parse("22222222-2222-2222-2222-222222222222"), fields);
}

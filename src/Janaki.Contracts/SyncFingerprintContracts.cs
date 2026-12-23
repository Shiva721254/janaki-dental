namespace Janaki.Contracts;

// Fields must come from module-owned typed normalization, never directly from client JSON.
public sealed record CanonicalSyncOperation(
    string OperationType,
    Guid ResourceId,
    long ExpectedRowVersion,
    Guid ActorAccountId,
    IReadOnlyDictionary<string, string?> NormalizedPayloadFields)
{
    public override string ToString() => $"CanonicalSyncOperation {{ OperationType = {OperationType}, ResourceId = {ResourceId}, Payload = [REDACTED] }}";
}

public interface ICanonicalSyncFingerprint
{
    byte[] Compute(CanonicalSyncOperation operation);
}

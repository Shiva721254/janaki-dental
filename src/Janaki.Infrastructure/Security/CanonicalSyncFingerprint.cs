using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Janaki.Contracts;

namespace Janaki.Infrastructure.Security;

public sealed class CanonicalSyncFingerprint : ICanonicalSyncFingerprint
{
    public byte[] Compute(CanonicalSyncOperation operation)
    {
        Validate(operation);
        using var buffer = new MemoryStream();
        using var writer = new Utf8JsonWriter(buffer);
        WriteOperation(writer, operation);
        writer.Flush();
        return SHA256.HashData(buffer.ToArray());
    }

    private static void WriteOperation(Utf8JsonWriter writer, CanonicalSyncOperation operation)
    {
        writer.WriteStartObject();
        writer.WriteString("actor_account_id", operation.ActorAccountId.ToString("D"));
        writer.WriteString("expected_row_version", operation.ExpectedRowVersion.ToString(CultureInfo.InvariantCulture));
        writer.WriteString("operation_type", operation.OperationType);
        writer.WritePropertyName("payload");
        WriteFields(writer, operation.NormalizedPayloadFields);
        writer.WriteString("resource_id", operation.ResourceId.ToString("D"));
        writer.WriteEndObject();
    }

    private static void WriteFields(Utf8JsonWriter writer, IReadOnlyDictionary<string, string?> fields)
    {
        writer.WriteStartObject();
        foreach (var field in fields.OrderBy(field => field.Key, StringComparer.Ordinal))
            writer.WriteString(field.Key, field.Value?.Normalize(NormalizationForm.FormC));
        writer.WriteEndObject();
    }

    private static void Validate(CanonicalSyncOperation operation)
    {
        if (operation.ActorAccountId == Guid.Empty || operation.ResourceId == Guid.Empty || operation.ExpectedRowVersion < 0)
            throw new ArgumentException("Invalid synchronization operation identity or version.");
        if (!IsToken(operation.OperationType) || operation.NormalizedPayloadFields.Count > 64)
            throw new ArgumentException("Invalid synchronization operation type or field count.");
        if (operation.NormalizedPayloadFields.Any(field => !IsToken(field.Key) || field.Value?.Length > 4096))
            throw new ArgumentException("Invalid synchronization payload field.");
    }

    private static bool IsToken(string value) =>
        value.Length is > 0 and <= 64 && value.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '_' or '.');
}

using System.Globalization;
using System.Text.Json;
using Janaki.Contracts;

namespace Janaki.Infrastructure.Security;

internal static class SyncReceiptCanonicalJson
{
    internal static byte[] Serialize(string keyId, SyncReceiptContent content)
    {
        Validate(content);
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);
        WritePayload(writer, keyId, content);
        writer.Flush();
        return stream.ToArray();
    }

    private static void WritePayload(Utf8JsonWriter writer, string keyId, SyncReceiptContent c)
    {
        writer.WriteStartObject();
        writer.WriteString("actor_account_id", c.ActorAccountId.ToString("D"));
        writer.WriteString("device_id", c.DeviceId);
        writer.WriteString("key_id", keyId);
        writer.WriteString("occurred_utc", c.OccurredUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture));
        writer.WriteString("operation_id", c.OperationId.ToString("D"));
        writer.WriteString("outcome", c.Outcome);
        writer.WriteString("server_row_version", c.ServerRowVersion?.ToString(CultureInfo.InvariantCulture));
        writer.WriteString("sync_receipt_id", c.SyncReceiptId.ToString("D"));
        writer.WriteEndObject();
    }

    private static void Validate(SyncReceiptContent c)
    {
        if (c.SyncReceiptId == Guid.Empty || c.OperationId == Guid.Empty || c.ActorAccountId == Guid.Empty)
            throw new ArgumentException("Receipt identities must not be empty.");
        if (string.IsNullOrWhiteSpace(c.DeviceId) || c.DeviceId.Length > 128 || c.DeviceId.Trim() != c.DeviceId || c.DeviceId.Any(char.IsControl))
            throw new ArgumentException("Invalid receipt device identity.");
        if (c.Outcome is not (SyncReceiptOutcome.Accepted or SyncReceiptOutcome.Conflict))
            throw new ArgumentException("Invalid receipt outcome.");
        if (c.ServerRowVersion is <= 0 || (c.Outcome == SyncReceiptOutcome.Accepted && c.ServerRowVersion is null))
            throw new ArgumentException("Invalid receipt row version.");
    }
}

using Janaki.Contracts;
using Npgsql;
using NpgsqlTypes;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresPublicRequestInboxRepository(PostgresClinicTransactionScope scope) : IPublicRequestInboxRepository
{
    private const string Columns =
        "external_request_id, payload_hash, requester_label, preferred_treatment_code, preferred_date, preferred_window, status, submitted_utc, pulled_utc, reviewed_by_account_id, reviewed_utc, review_note";

    private const string ListPendingSql = """
        SELECT external_request_id, payload_hash, requester_label, preferred_treatment_code, preferred_date, preferred_window, status, submitted_utc, pulled_utc, reviewed_by_account_id, reviewed_utc, review_note
        FROM appointments.public_request_inbox
        WHERE status = @status
        ORDER BY preferred_date, submitted_utc, external_request_id;
        """;

    private const string InsertSql = """
        INSERT INTO appointments.public_request_inbox (
            external_request_id, payload_hash, requester_label, preferred_treatment_code,
            preferred_date, preferred_window, status, submitted_utc, pulled_utc,
            reviewed_by_account_id, reviewed_utc, review_note)
        VALUES (
            @id, @payloadHash, @requesterLabel, @treatmentCode,
            @preferredDate, @preferredWindow, @status, @submittedUtc, @pulledUtc,
            @reviewedBy, @reviewedUtc, @reviewNote)
        ON CONFLICT (external_request_id) DO NOTHING;
        """;

    private const string UpdateStatusSql = """
        UPDATE appointments.public_request_inbox
        SET status = @newStatus,
            reviewed_by_account_id = @reviewedBy,
            reviewed_utc = @reviewedUtc,
            review_note = @note
        WHERE external_request_id = @id AND status = @expectedStatus;
        """;

    public async Task<PulledPublicRequestRecord?> FindAsync(Guid externalRequestId, CancellationToken cancellationToken)
    {
        await using var cmd = scope.CreateCommand($"SELECT {Columns} FROM appointments.public_request_inbox WHERE external_request_id = @id;");
        cmd.Parameters.AddWithValue("id", externalRequestId);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? Map(reader) : null;
    }

    public async Task<IReadOnlyList<PulledPublicRequestRecord>> ListPendingAsync(CancellationToken cancellationToken)
    {
        await using var cmd = scope.CreateCommand(ListPendingSql);
        cmd.Parameters.AddWithValue("status", PulledRequestStatus.PendingReview);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var rows = new List<PulledPublicRequestRecord>();
        while (await reader.ReadAsync(cancellationToken)) rows.Add(Map(reader));
        return rows;
    }

    public async Task<bool> TryInsertAsync(PulledPublicRequestRecord record, CancellationToken cancellationToken)
    {
        await using var cmd = scope.CreateCommand(InsertSql);
        AddPayloadParameters(cmd, record);
        AddLifecycleParameters(cmd, record);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public async Task<bool> TryUpdateStatusAsync(
        Guid externalRequestId,
        string expectedStatus,
        string newStatus,
        Guid reviewedByAccountId,
        DateTimeOffset reviewedUtc,
        string? note,
        CancellationToken cancellationToken)
    {
        await using var cmd = scope.CreateCommand(UpdateStatusSql);
        cmd.Parameters.AddWithValue("id", externalRequestId);
        cmd.Parameters.AddWithValue("expectedStatus", expectedStatus);
        cmd.Parameters.AddWithValue("newStatus", newStatus);
        cmd.Parameters.AddWithValue("reviewedBy", reviewedByAccountId);
        cmd.Parameters.AddWithValue("reviewedUtc", reviewedUtc);
        cmd.Parameters.AddWithValue("note", NpgsqlDbType.Text, (object?)note ?? DBNull.Value);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    private static void AddPayloadParameters(NpgsqlCommand cmd, PulledPublicRequestRecord record)
    {
        cmd.Parameters.AddWithValue("id", record.ExternalRequestId);
        cmd.Parameters.AddWithValue("payloadHash", record.PayloadHash);
        cmd.Parameters.AddWithValue("requesterLabel", record.RequesterLabel);
        cmd.Parameters.AddWithValue("treatmentCode", record.PreferredTreatmentCode);
        cmd.Parameters.AddWithValue("preferredDate", NpgsqlDbType.Date, record.PreferredDate);
        cmd.Parameters.AddWithValue("preferredWindow", record.PreferredWindow);
    }

    private static void AddLifecycleParameters(NpgsqlCommand cmd, PulledPublicRequestRecord record)
    {
        cmd.Parameters.AddWithValue("status", record.Status);
        cmd.Parameters.AddWithValue("submittedUtc", record.SubmittedUtc);
        cmd.Parameters.AddWithValue("pulledUtc", record.PulledUtc);
        cmd.Parameters.AddWithValue("reviewedBy", NpgsqlDbType.Uuid, (object?)record.ReviewedByAccountId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("reviewedUtc", NpgsqlDbType.TimestampTz, (object?)record.ReviewedUtc ?? DBNull.Value);
        cmd.Parameters.AddWithValue("reviewNote", NpgsqlDbType.Text, (object?)record.ReviewNote ?? DBNull.Value);
    }

    private static PulledPublicRequestRecord Map(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3),
        r.GetFieldValue<DateOnly>(4), r.GetString(5), r.GetString(6),
        r.GetFieldValue<DateTimeOffset>(7), r.GetFieldValue<DateTimeOffset>(8),
        r.IsDBNull(9) ? null : r.GetGuid(9),
        r.IsDBNull(10) ? null : r.GetFieldValue<DateTimeOffset>(10),
        r.IsDBNull(11) ? null : r.GetString(11));
}

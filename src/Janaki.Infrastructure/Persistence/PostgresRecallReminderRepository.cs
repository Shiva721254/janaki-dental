using Janaki.Contracts;
using Npgsql;
using NpgsqlTypes;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresRecallReminderRepository(PostgresClinicTransactionScope scope) : IRecallReminderRepository
{
    private const string Columns =
        "recall_id, patient_id, due_date, reason, status, notes, created_by_account_id, created_utc, updated_by_account_id, updated_utc";

    private const string ListDueSql = """
        SELECT recall_id, patient_id, due_date, reason, status, notes, created_by_account_id, created_utc, updated_by_account_id, updated_utc
        FROM appointments.recall_reminder
        WHERE status = @status AND due_date <= @upToDate
        ORDER BY due_date, created_utc, recall_id;
        """;

    private const string ListByPatientSql = """
        SELECT recall_id, patient_id, due_date, reason, status, notes, created_by_account_id, created_utc, updated_by_account_id, updated_utc
        FROM appointments.recall_reminder
        WHERE patient_id = @patientId
        ORDER BY due_date, created_utc, recall_id;
        """;

    private const string InsertSql = """
        INSERT INTO appointments.recall_reminder (
            recall_id, patient_id, due_date, reason, status, notes,
            created_by_account_id, created_utc, updated_by_account_id, updated_utc)
        VALUES (
            @id, @patientId, @dueDate, @reason, @status, @notes,
            @createdBy, @createdUtc, @updatedBy, @updatedUtc)
        ON CONFLICT (recall_id) DO NOTHING;
        """;

    private const string UpdateStatusSql = """
        UPDATE appointments.recall_reminder
        SET status = @newStatus,
            notes = COALESCE(@notes, notes),
            updated_by_account_id = @updatedBy,
            updated_utc = @updatedUtc
        WHERE recall_id = @id;
        """;

    public async Task<RecallReminderRecord?> FindAsync(Guid recallId, CancellationToken cancellationToken)
    {
        await using var cmd = scope.CreateCommand($"SELECT {Columns} FROM appointments.recall_reminder WHERE recall_id = @id;");
        cmd.Parameters.AddWithValue("id", recallId);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? Map(reader) : null;
    }

    public async Task<IReadOnlyList<RecallReminderRecord>> ListDueUpToAsync(DateOnly upToDate, CancellationToken cancellationToken)
    {
        await using var cmd = scope.CreateCommand(ListDueSql);
        cmd.Parameters.AddWithValue("status", RecallStatus.Pending);
        cmd.Parameters.AddWithValue("upToDate", NpgsqlDbType.Date, upToDate);
        return await ReadAllAsync(cmd, cancellationToken);
    }

    public async Task<IReadOnlyList<RecallReminderRecord>> ListByPatientAsync(Guid patientId, CancellationToken cancellationToken)
    {
        await using var cmd = scope.CreateCommand(ListByPatientSql);
        cmd.Parameters.AddWithValue("patientId", patientId);
        return await ReadAllAsync(cmd, cancellationToken);
    }

    public async Task<bool> TryInsertAsync(RecallReminderRecord record, CancellationToken cancellationToken)
    {
        await using var cmd = scope.CreateCommand(InsertSql);
        AddCoreParameters(cmd, record);
        AddAuditParameters(cmd, record);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public async Task<bool> TryUpdateStatusAsync(
        Guid recallId,
        string newStatus,
        string? notes,
        Guid actorAccountId,
        DateTimeOffset updatedUtc,
        CancellationToken cancellationToken)
    {
        await using var cmd = scope.CreateCommand(UpdateStatusSql);
        cmd.Parameters.AddWithValue("id", recallId);
        cmd.Parameters.AddWithValue("newStatus", newStatus);
        cmd.Parameters.AddWithValue("notes", NpgsqlDbType.Text, (object?)notes ?? DBNull.Value);
        cmd.Parameters.AddWithValue("updatedBy", actorAccountId);
        cmd.Parameters.AddWithValue("updatedUtc", updatedUtc);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    private static async Task<IReadOnlyList<RecallReminderRecord>> ReadAllAsync(NpgsqlCommand cmd, CancellationToken cancellationToken)
    {
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var rows = new List<RecallReminderRecord>();
        while (await reader.ReadAsync(cancellationToken)) rows.Add(Map(reader));
        return rows;
    }

    private static void AddCoreParameters(NpgsqlCommand cmd, RecallReminderRecord record)
    {
        cmd.Parameters.AddWithValue("id", record.RecallId);
        cmd.Parameters.AddWithValue("patientId", record.PatientId);
        cmd.Parameters.AddWithValue("dueDate", NpgsqlDbType.Date, record.DueDate);
        cmd.Parameters.AddWithValue("reason", record.Reason);
        cmd.Parameters.AddWithValue("status", record.Status);
        cmd.Parameters.AddWithValue("notes", NpgsqlDbType.Text, (object?)record.Notes ?? DBNull.Value);
    }

    private static void AddAuditParameters(NpgsqlCommand cmd, RecallReminderRecord record)
    {
        cmd.Parameters.AddWithValue("createdBy", record.CreatedByAccountId);
        cmd.Parameters.AddWithValue("createdUtc", record.CreatedUtc);
        cmd.Parameters.AddWithValue("updatedBy", NpgsqlDbType.Uuid, (object?)record.UpdatedByAccountId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("updatedUtc", NpgsqlDbType.TimestampTz, (object?)record.UpdatedUtc ?? DBNull.Value);
    }

    private static RecallReminderRecord Map(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.GetFieldValue<DateOnly>(2),
        r.GetString(3), r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5),
        r.GetGuid(6), r.GetFieldValue<DateTimeOffset>(7),
        r.IsDBNull(8) ? null : r.GetGuid(8),
        r.IsDBNull(9) ? null : r.GetFieldValue<DateTimeOffset>(9));
}

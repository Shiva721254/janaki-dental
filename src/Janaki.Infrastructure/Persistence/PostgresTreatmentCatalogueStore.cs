using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresTreatmentCatalogueStore(PostgresClinicTransactionScope transactionScope)
    : ITreatmentCatalogueStore
{
    private const string SelectColumns =
        "treatment_id, code, name, default_duration_minutes, default_fee_npr, is_active, row_version";

    private const string InsertSql = """
        INSERT INTO catalogue.treatment (treatment_id, code, name, default_duration_minutes, default_fee_npr, is_active, row_version)
        VALUES (@id, @code, @name, @duration, @fee, @active, @version)
        ON CONFLICT (code) DO NOTHING;
        """;

    private const string UpdateCasSql = """
        UPDATE catalogue.treatment
        SET name = @name,
            default_duration_minutes = @duration,
            default_fee_npr = @fee,
            is_active = @active,
            row_version = @newVersion
        WHERE treatment_id = @id AND row_version = @expectedVersion;
        """;

    public async Task<TreatmentRecord?> FindByIdAsync(Guid treatmentId, CancellationToken cancellationToken)
    {
        await using var cmd = transactionScope.CreateCommand(
            $"SELECT {SelectColumns} FROM catalogue.treatment WHERE treatment_id = @id;");
        cmd.Parameters.AddWithValue("id", treatmentId);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapRecord(reader) : null;
    }

    public async Task<TreatmentRecord?> FindForBookingAsync(Guid treatmentId, CancellationToken ct)
    {
        await using var cmd = transactionScope.CreateCommand($"SELECT {SelectColumns} FROM catalogue.treatment WHERE treatment_id=@id FOR SHARE;");
        if (cmd.Transaction is null) throw new InvalidOperationException("Booking reference requires a clinic transaction.");
        cmd.Parameters.AddWithValue("id", treatmentId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? MapRecord(reader) : null;
    }

    public async Task<TreatmentRecord?> FindByCodeAsync(string normalizedCode, CancellationToken cancellationToken)
    {
        await using var cmd = transactionScope.CreateCommand(
            $"SELECT {SelectColumns} FROM catalogue.treatment WHERE code = @code;");
        cmd.Parameters.AddWithValue("code", normalizedCode);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapRecord(reader) : null;
    }

    public async Task<IReadOnlyList<TreatmentRecord>> ListAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        var filter = includeInactive ? string.Empty : "WHERE is_active = TRUE ";
        await using var cmd = transactionScope.CreateCommand(
            $"SELECT {SelectColumns} FROM catalogue.treatment {filter}ORDER BY code;");
        var results = new List<TreatmentRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) results.Add(MapRecord(reader));
        return results;
    }

    public async Task<TreatmentWriteOutcome> TryInsertAsync(TreatmentRecord record, CancellationToken cancellationToken)
    {
        await using var cmd = transactionScope.CreateCommand(InsertSql);
        AddInsertParameters(cmd, record);
        var affected = await cmd.ExecuteNonQueryAsync(cancellationToken);
        return affected == 1 ? TreatmentWriteOutcome.Applied : TreatmentWriteOutcome.DuplicateCode;
    }

    public async Task<TreatmentWriteOutcome> TryUpdateCompareAndSwapAsync(
        TreatmentRecord updated,
        long expectedRowVersion,
        CancellationToken cancellationToken)
    {
        await using var cmd = transactionScope.CreateCommand(UpdateCasSql);
        AddUpdateParameters(cmd, updated, expectedRowVersion);
        if (await cmd.ExecuteNonQueryAsync(cancellationToken) == 1)
            return TreatmentWriteOutcome.Applied;
        return await ExistsByIdAsync(updated.TreatmentId, cancellationToken)
            ? TreatmentWriteOutcome.ConcurrencyConflict
            : TreatmentWriteOutcome.NotFound;
    }

    private async Task<bool> ExistsByIdAsync(Guid treatmentId, CancellationToken cancellationToken)
    {
        await using var cmd = transactionScope.CreateCommand(
            "SELECT 1 FROM catalogue.treatment WHERE treatment_id = @id;");
        cmd.Parameters.AddWithValue("id", treatmentId);
        return await cmd.ExecuteScalarAsync(cancellationToken) is not null;
    }

    private static void AddInsertParameters(NpgsqlCommand cmd, TreatmentRecord r)
    {
        cmd.Parameters.AddWithValue("id", r.TreatmentId);
        cmd.Parameters.AddWithValue("code", r.Code);
        cmd.Parameters.AddWithValue("name", r.Name);
        cmd.Parameters.AddWithValue("duration", r.DefaultDurationMinutes);
        cmd.Parameters.AddWithValue("fee", r.DefaultFeeNpr);
        cmd.Parameters.AddWithValue("active", r.IsActive);
        cmd.Parameters.AddWithValue("version", r.RowVersion);
    }

    private static void AddUpdateParameters(NpgsqlCommand cmd, TreatmentRecord r, long expectedRowVersion)
    {
        cmd.Parameters.AddWithValue("id", r.TreatmentId);
        cmd.Parameters.AddWithValue("name", r.Name);
        cmd.Parameters.AddWithValue("duration", r.DefaultDurationMinutes);
        cmd.Parameters.AddWithValue("fee", r.DefaultFeeNpr);
        cmd.Parameters.AddWithValue("active", r.IsActive);
        cmd.Parameters.AddWithValue("newVersion", r.RowVersion);
        cmd.Parameters.AddWithValue("expectedVersion", expectedRowVersion);
    }

    private static TreatmentRecord MapRecord(NpgsqlDataReader r) =>
        new(
            r.GetGuid(0),
            r.GetString(1),
            r.GetString(2),
            r.GetInt32(3),
            r.GetDecimal(4),
            r.GetBoolean(5),
            r.GetInt64(6));
}

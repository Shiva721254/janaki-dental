using Janaki.Contracts;
using Npgsql;
using NpgsqlTypes;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresPatientRepository(PostgresClinicTransactionScope scope) : IPatientRepository
{
    private const string Columns = "patient_id, clinic_number, full_name, phone, date_of_birth, notes_non_clinical, is_active, row_version, created_utc, updated_utc";
    private const string SearchSql = """
        SELECT patient_id, clinic_number, full_name, phone, date_of_birth, notes_non_clinical, is_active, row_version, created_utc, updated_utc
        FROM patients.patient
        WHERE (@list OR (@name IS NOT NULL AND lower(full_name) = lower(@name)) OR (@phone IS NOT NULL AND phone = @phone))
          AND (@all OR patient_id = ANY(@ids))
        ORDER BY lower(full_name), patient_id LIMIT @limit;
        """;
    private const string InsertSql = """
        INSERT INTO patients.patient (patient_id, clinic_number, full_name, phone, date_of_birth, notes_non_clinical, is_active, row_version, created_utc, updated_utc)
        VALUES (@id, @clinic, @name, @phone, @birth, @notes, @active, @version, @created, @updated)
        ON CONFLICT DO NOTHING;
        """;
    private const string UpdateSql = """
        UPDATE patients.patient
        SET full_name=@name, phone=@phone, date_of_birth=@birth, notes_non_clinical=@notes,
            is_active=@active, row_version=@version, updated_utc=@updated
        WHERE patient_id=@id AND row_version=@expected AND is_active=TRUE AND @version=row_version+1;
        """;

    public async Task<PatientRecord?> FindAsync(Guid id, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand($"SELECT {Columns} FROM patients.patient WHERE patient_id=@id;");
        cmd.Parameters.AddWithValue("id", id);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Map(reader) : null;
    }

    public async Task<IReadOnlyList<PatientRecord>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        await using var cmd = scope.CreateRequiredCommand($"SELECT {Columns} FROM patients.patient WHERE patient_id=ANY(@ids) ORDER BY patient_id;");
        cmd.Parameters.AddWithValue("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, ids.ToArray());
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var results = new List<PatientRecord>();
        while (await reader.ReadAsync(ct)) results.Add(Map(reader));
        return results;
    }

    public async Task<PatientRecord?> FindForBookingAsync(Guid id, CancellationToken ct)
    {
        await using var cmd = scope.CreateRequiredCommand($"SELECT {Columns} FROM patients.patient WHERE patient_id=@id FOR SHARE;");
        cmd.Parameters.AddWithValue("id", id);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Map(reader) : null;
    }

    public async Task<IReadOnlyList<PatientRecord>> SearchAsync(PatientSearchCriteria criteria, IReadOnlyCollection<Guid>? assignedIds, int limit, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(SearchSql);
        AddSearchParameters(cmd, criteria, assignedIds, limit);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var results = new List<PatientRecord>();
        while (await reader.ReadAsync(ct)) results.Add(Map(reader));
        return results;
    }

    public async Task<bool> TryInsertAsync(PatientRecord patient, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(InsertSql);
        AddMutationParameters(cmd, patient);
        cmd.Parameters.AddWithValue("clinic", patient.ClinicNumber);
        cmd.Parameters.AddWithValue("created", patient.CreatedUtc);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<bool> TryUpdateAsync(PatientRecord patient, long expectedRowVersion, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(UpdateSql);
        AddMutationParameters(cmd, patient);
        cmd.Parameters.AddWithValue("expected", expectedRowVersion);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    private static void AddSearchParameters(NpgsqlCommand cmd, PatientSearchCriteria criteria, IReadOnlyCollection<Guid>? assignedIds, int limit)
    {
        cmd.Parameters.AddWithValue("list", criteria.IsListAll);
        cmd.Parameters.AddWithValue("name", NpgsqlDbType.Text, (object?)criteria.NormalizedName ?? DBNull.Value);
        cmd.Parameters.AddWithValue("phone", NpgsqlDbType.Text, (object?)criteria.NormalizedPhone ?? DBNull.Value);
        cmd.Parameters.AddWithValue("all", assignedIds is null);
        cmd.Parameters.AddWithValue("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, assignedIds?.ToArray() ?? []);
        cmd.Parameters.AddWithValue("limit", Math.Clamp(limit, 1, 50));
    }

    private static void AddMutationParameters(NpgsqlCommand cmd, PatientRecord patient)
    {
        cmd.Parameters.AddWithValue("id", patient.PatientId);
        cmd.Parameters.AddWithValue("name", patient.FullName);
        cmd.Parameters.AddWithValue("phone", NpgsqlDbType.Text, (object?)patient.Phone ?? DBNull.Value);
        cmd.Parameters.AddWithValue("birth", NpgsqlDbType.Date, (object?)patient.DateOfBirth ?? DBNull.Value);
        cmd.Parameters.AddWithValue("notes", patient.NotesNonClinical);
        cmd.Parameters.AddWithValue("active", patient.IsActive);
        cmd.Parameters.AddWithValue("version", patient.RowVersion);
        cmd.Parameters.AddWithValue("updated", patient.UpdatedUtc);
    }

    private static PatientRecord Map(NpgsqlDataReader reader) => new(
        reader.GetGuid(0), reader.GetString(1), reader.GetString(2),
        reader.IsDBNull(3) ? null : reader.GetString(3),
        reader.IsDBNull(4) ? null : reader.GetFieldValue<DateOnly>(4),
        reader.GetString(5), reader.GetBoolean(6), reader.GetInt64(7),
        reader.GetFieldValue<DateTimeOffset>(8), reader.GetFieldValue<DateTimeOffset>(9));
}

internal sealed class PostgresPatientAssignmentRepository(PostgresClinicTransactionScope scope) : IPatientAssignmentRepository
{
    private const string AssignedSql = """
        SELECT DISTINCT patient_id FROM appointments.appointment
        WHERE dentist_account_id=@dentist AND end_utc>=@now AND status NOT IN ('cancelled','no_show');
        """;

    public async Task<IReadOnlyCollection<Guid>> GetAssignedPatientIdsAsync(Guid dentistAccountId, DateTimeOffset utcNow, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(AssignedSql);
        cmd.Parameters.AddWithValue("dentist", dentistAccountId);
        cmd.Parameters.AddWithValue("now", utcNow);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var ids = new List<Guid>();
        while (await reader.ReadAsync(ct)) ids.Add(reader.GetGuid(0));
        return ids;
    }
}

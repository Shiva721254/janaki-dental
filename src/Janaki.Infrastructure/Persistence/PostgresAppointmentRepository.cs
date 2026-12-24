using Janaki.Contracts;
using Npgsql;
using NpgsqlTypes;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresAppointmentRepository(PostgresClinicTransactionScope scope) : IAppointmentRepository
{
    private const string Columns = "appointment_id, patient_id, dentist_account_id, treatment_id, chair_number, start_utc, end_utc, status, row_version";
    private const string InsertSql = """
        INSERT INTO appointments.appointment (appointment_id, patient_id, dentist_account_id, treatment_id, chair_number, start_utc, end_utc, status, row_version)
        VALUES (@id, @patient, @dentist, @treatment, @chair, @start, @end, @status, @version)
        ON CONFLICT (appointment_id) DO NOTHING;
        """;
    private const string UpdateSql = """
        UPDATE appointments.appointment SET dentist_account_id=@dentist, treatment_id=@treatment,
            chair_number=@chair, start_utc=@start, end_utc=@end, status=@status, row_version=@version
        WHERE appointment_id=@id AND patient_id=@patient AND row_version=@expected AND status='scheduled' AND @version=row_version+1;
        """;
    private const string DaySql = """
        SELECT appointment_id, patient_id, dentist_account_id, treatment_id, chair_number, start_utc, end_utc, status, row_version
        FROM appointments.appointment WHERE start_utc < @end AND end_utc > @start
            AND (@dentist IS NULL OR dentist_account_id=@dentist)
        ORDER BY start_utc, chair_number, appointment_id LIMIT @limit;
        """;
    private const string Savepoint = "appointment_mutation";
    private const string WriteLockSql = "SELECT pg_advisory_xact_lock(4867139, 4);";

    public async Task<AppointmentRecord?> FindAsync(Guid appointmentId, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand($"SELECT {Columns} FROM appointments.appointment WHERE appointment_id=@id;");
        cmd.Parameters.AddWithValue("id", appointmentId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Map(reader) : null;
    }

    public async Task<IReadOnlyList<AppointmentRecord>> ListAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, Guid? dentistAccountId, CancellationToken ct, int? limit = null)
    {
        await using var cmd = scope.CreateCommand(DaySql);
        cmd.Parameters.AddWithValue("start", startUtc);
        cmd.Parameters.AddWithValue("end", endUtc);
        cmd.Parameters.AddWithValue("dentist", NpgsqlDbType.Uuid, (object?)dentistAccountId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("limit", NpgsqlDbType.Integer, (object?)limit ?? DBNull.Value);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var rows = new List<AppointmentRecord>();
        while (await reader.ReadAsync(ct)) rows.Add(Map(reader));
        return rows;
    }

    public async Task<AppointmentWriteOutcome> TryInsertAsync(AppointmentRecord appointment, CancellationToken ct)
    {
        await AcquireWriteLockAsync(ct);
        await using var cmd = scope.CreateRequiredCommand(InsertSql);
        AddParameters(cmd, appointment);
        return await ExecuteMutationAsync(cmd, ct);
    }

    public async Task<AppointmentWriteOutcome> TryUpdateAsync(AppointmentRecord appointment, long expectedRowVersion, CancellationToken ct)
    {
        await AcquireWriteLockAsync(ct);
        await using var cmd = scope.CreateRequiredCommand(UpdateSql);
        AddParameters(cmd, appointment);
        cmd.Parameters.AddWithValue("expected", expectedRowVersion);
        return await ExecuteMutationAsync(cmd, ct);
    }

    // One transaction-scoped lock orders clinic appointment writes; the exclusion constraint still decides collisions.
    private async Task AcquireWriteLockAsync(CancellationToken ct)
    {
        await using var cmd = scope.CreateRequiredCommand(WriteLockSql);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<AppointmentWriteOutcome> ExecuteMutationAsync(NpgsqlCommand cmd, CancellationToken ct)
    {
        var transaction = cmd.Transaction ?? throw new InvalidOperationException("Appointment mutation requires a clinic transaction.");
        await transaction.SaveAsync(Savepoint, ct);
        try
        {
            var affected = await cmd.ExecuteNonQueryAsync(ct);
            await transaction.ReleaseAsync(Savepoint, ct);
            return affected == 1 ? AppointmentWriteOutcome.Applied : AppointmentWriteOutcome.VersionConflict;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ExclusionViolation && ex.ConstraintName == "excl_appointment_active_chair_overlap")
        {
            await transaction.RollbackAsync(Savepoint, ct);
            await transaction.ReleaseAsync(Savepoint, ct);
            return AppointmentWriteOutcome.ChairConflict;
        }
    }

    private static void AddParameters(NpgsqlCommand cmd, AppointmentRecord a)
    {
        cmd.Parameters.AddWithValue("id", a.AppointmentId);
        cmd.Parameters.AddWithValue("patient", a.PatientId);
        cmd.Parameters.AddWithValue("dentist", a.DentistAccountId);
        cmd.Parameters.AddWithValue("treatment", NpgsqlDbType.Uuid, (object?)a.TreatmentId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("chair", a.ChairNumber);
        cmd.Parameters.AddWithValue("start", a.StartUtc);
        cmd.Parameters.AddWithValue("end", a.EndUtc);
        cmd.Parameters.AddWithValue("status", a.Status);
        cmd.Parameters.AddWithValue("version", a.RowVersion);
    }

    private static AppointmentRecord Map(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2),
        r.IsDBNull(3) ? null : r.GetGuid(3), r.GetInt32(4), r.GetFieldValue<DateTimeOffset>(5),
        r.GetFieldValue<DateTimeOffset>(6), r.GetString(7), r.GetInt64(8));
}

internal sealed class UnavailableAppointmentRepository : IAppointmentRepository
{
    private static Task<T> Required<T>() => Task.FromException<T>(new InvalidOperationException("P03 persistence requires PostgreSQL."));

    public Task<AppointmentRecord?> FindAsync(Guid appointmentId, CancellationToken ct) => Required<AppointmentRecord?>();

    public Task<IReadOnlyList<AppointmentRecord>> ListAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, Guid? dentistAccountId, CancellationToken ct, int? limit = null) =>
        Required<IReadOnlyList<AppointmentRecord>>();

    public Task<AppointmentWriteOutcome> TryInsertAsync(AppointmentRecord appointment, CancellationToken ct) => Required<AppointmentWriteOutcome>();

    public Task<AppointmentWriteOutcome> TryUpdateAsync(AppointmentRecord appointment, long expectedRowVersion, CancellationToken ct) =>
        Required<AppointmentWriteOutcome>();
}

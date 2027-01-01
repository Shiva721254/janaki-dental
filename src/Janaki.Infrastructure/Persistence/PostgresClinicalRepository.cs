using System.Text.Json;
using Janaki.Contracts;
using Npgsql;
using NpgsqlTypes;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresClinicalRepository(PostgresClinicTransactionScope scope) : IClinicalRepository
{
    private const string HistoryColumns = "entry_id, patient_id, category, status, summary, source, observed_date, reason_if_unknown, reconciles_entry_id, recorded_by_account_id, recorded_utc";
    private const string ChartColumns = "entry_id, patient_id, fdi_tooth_number, is_primary_tooth, surface, finding_kind, finding_label, notes, corrects_entry_id, correction_reason, recorded_by_account_id, recorded_utc";
    private const string VisitColumns = "visit_id, patient_id, appointment_id, status, diagnosis, treatment_summary, clinical_notes, paper_provenance, paper_recorded_date, amends_visit_id, amendment_reason, author_account_id, created_utc, finalized_utc, row_version";
    private const string PlanColumns = "plan_id, patient_id, title, steps_json, created_by_account_id, created_utc, row_version";
    private const string ImageColumns = "image_id, patient_id, visit_id, modality, content_type, byte_length, sha256_hex, is_for_presentation, synthetic_storage_key, link_correction_reason, uploaded_by_account_id, uploaded_utc";

    private const string InsertHistorySql = """
        INSERT INTO clinical.medical_history (entry_id, patient_id, category, status, summary, source, observed_date, reason_if_unknown, reconciles_entry_id, recorded_by_account_id, recorded_utc)
        VALUES (@id, @patient, @category, @status, @summary, @source, @observed, @reason, @reconciles, @actor, @recorded)
        ON CONFLICT (entry_id) DO NOTHING;
        """;

    private const string InsertChartSql = """
        INSERT INTO clinical.dental_chart (entry_id, patient_id, fdi_tooth_number, is_primary_tooth, surface, finding_kind, finding_label, notes, corrects_entry_id, correction_reason, recorded_by_account_id, recorded_utc)
        VALUES (@id, @patient, @tooth, @primary, @surface, @kind, @label, @notes, @corrects, @reason, @actor, @recorded)
        ON CONFLICT (entry_id) DO NOTHING;
        """;

    private const string InsertVisitSql = """
        INSERT INTO clinical.clinical_visit (visit_id, patient_id, appointment_id, status, diagnosis, treatment_summary, clinical_notes, paper_provenance, paper_recorded_date, amends_visit_id, amendment_reason, author_account_id, created_utc, finalized_utc, row_version)
        VALUES (@id, @patient, @appointment, @status, @diagnosis, @summary, @notes, @provenance, @paperDate, @amends, @amendReason, @author, @created, @finalized, @version)
        ON CONFLICT (visit_id) DO NOTHING;
        """;

    private const string UpdateVisitSql = """
        UPDATE clinical.clinical_visit
        SET status=@status, diagnosis=@diagnosis, treatment_summary=@summary, clinical_notes=@notes,
            finalized_utc=@finalized, row_version=@version
        WHERE visit_id=@id AND row_version=@expected;
        """;

    private const string InsertPlanSql = """
        INSERT INTO clinical.treatment_plan (plan_id, patient_id, title, steps_json, created_by_account_id, created_utc, row_version)
        VALUES (@id, @patient, @title, @steps, @creator, @created, @version)
        ON CONFLICT (plan_id) DO NOTHING;
        """;

    private const string UpdatePlanSql = """
        UPDATE clinical.treatment_plan
        SET title=@title, steps_json=@steps, row_version=@version
        WHERE plan_id=@id AND row_version=@expected;
        """;

    private const string InsertImageSql = """
        INSERT INTO clinical.clinical_image (image_id, patient_id, visit_id, modality, content_type, byte_length, sha256_hex, is_for_presentation, synthetic_storage_key, link_correction_reason, uploaded_by_account_id, uploaded_utc)
        VALUES (@id, @patient, @visit, @modality, @contentType, @length, @sha256, @presentation, @storageKey, @reason, @uploader, @uploaded)
        ON CONFLICT (image_id) DO NOTHING;
        """;

    private const string UpdateImageLinkSql = """
        UPDATE clinical.clinical_image
        SET visit_id=@visit, link_correction_reason=@reason
        WHERE image_id=@id;
        """;

    public Task<IReadOnlyList<MedicalHistoryEntryRecord>> ListMedicalHistoryAsync(Guid patientId, CancellationToken ct) =>
        ReadListAsync($"SELECT {HistoryColumns} FROM clinical.medical_history WHERE patient_id=@id ORDER BY recorded_utc, entry_id;", patientId, MapHistory, ct);

    public Task<MedicalHistoryEntryRecord?> FindMedicalHistoryAsync(Guid entryId, CancellationToken ct) =>
        ReadSingleAsync($"SELECT {HistoryColumns} FROM clinical.medical_history WHERE entry_id=@id;", entryId, MapHistory, ct);

    public async Task<bool> TryInsertMedicalHistoryAsync(MedicalHistoryEntryRecord entry, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(InsertHistorySql);
        AddHistoryCoreParams(cmd, entry);
        AddHistoryMetaParams(cmd, entry);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public Task<IReadOnlyList<DentalChartEntryRecord>> ListDentalChartAsync(Guid patientId, CancellationToken ct) =>
        ReadListAsync($"SELECT {ChartColumns} FROM clinical.dental_chart WHERE patient_id=@id ORDER BY recorded_utc, entry_id;", patientId, MapChart, ct);

    public Task<DentalChartEntryRecord?> FindDentalChartEntryAsync(Guid entryId, CancellationToken ct) =>
        ReadSingleAsync($"SELECT {ChartColumns} FROM clinical.dental_chart WHERE entry_id=@id;", entryId, MapChart, ct);

    public async Task<bool> TryInsertDentalChartEntryAsync(DentalChartEntryRecord entry, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(InsertChartSql);
        AddChartCoreParams(cmd, entry);
        AddChartMetaParams(cmd, entry);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public Task<IReadOnlyList<ClinicalVisitRecord>> ListVisitsAsync(Guid patientId, CancellationToken ct) =>
        ReadListAsync($"SELECT {VisitColumns} FROM clinical.clinical_visit WHERE patient_id=@id ORDER BY created_utc, visit_id;", patientId, MapVisit, ct);

    public Task<ClinicalVisitRecord?> FindVisitAsync(Guid visitId, CancellationToken ct) =>
        ReadSingleAsync($"SELECT {VisitColumns} FROM clinical.clinical_visit WHERE visit_id=@id;", visitId, MapVisit, ct);

    public async Task<bool> TryInsertVisitAsync(ClinicalVisitRecord visit, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(InsertVisitSql);
        AddVisitCoreParams(cmd, visit);
        AddVisitMetaParams(cmd, visit);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<bool> TryUpdateVisitAsync(ClinicalVisitRecord visit, long expectedRowVersion, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(UpdateVisitSql);
        cmd.Parameters.AddWithValue("id", visit.VisitId);
        cmd.Parameters.AddWithValue("status", visit.Status);
        cmd.Parameters.AddWithValue("diagnosis", visit.Diagnosis);
        cmd.Parameters.AddWithValue("summary", visit.TreatmentSummary);
        cmd.Parameters.AddWithValue("notes", visit.ClinicalNotes);
        cmd.Parameters.AddWithValue("finalized", NpgsqlDbType.TimestampTz, (object?)visit.FinalizedUtc ?? DBNull.Value);
        cmd.Parameters.AddWithValue("version", visit.RowVersion);
        cmd.Parameters.AddWithValue("expected", expectedRowVersion);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public Task<IReadOnlyList<TreatmentPlanRecord>> ListTreatmentPlansAsync(Guid patientId, CancellationToken ct) =>
        ReadListAsync($"SELECT {PlanColumns} FROM clinical.treatment_plan WHERE patient_id=@id ORDER BY created_utc, plan_id;", patientId, MapPlan, ct);

    public Task<TreatmentPlanRecord?> FindTreatmentPlanAsync(Guid planId, CancellationToken ct) =>
        ReadSingleAsync($"SELECT {PlanColumns} FROM clinical.treatment_plan WHERE plan_id=@id;", planId, MapPlan, ct);

    public async Task<bool> TryInsertTreatmentPlanAsync(TreatmentPlanRecord plan, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(InsertPlanSql);
        cmd.Parameters.AddWithValue("id", plan.PlanId);
        cmd.Parameters.AddWithValue("patient", plan.PatientId);
        cmd.Parameters.AddWithValue("title", plan.Title);
        cmd.Parameters.AddWithValue("steps", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(plan.Steps));
        cmd.Parameters.AddWithValue("creator", plan.CreatedByAccountId);
        cmd.Parameters.AddWithValue("created", plan.CreatedUtc);
        cmd.Parameters.AddWithValue("version", plan.RowVersion);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<bool> TryUpdateTreatmentPlanAsync(TreatmentPlanRecord plan, long expectedRowVersion, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(UpdatePlanSql);
        cmd.Parameters.AddWithValue("id", plan.PlanId);
        cmd.Parameters.AddWithValue("title", plan.Title);
        cmd.Parameters.AddWithValue("steps", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(plan.Steps));
        cmd.Parameters.AddWithValue("version", plan.RowVersion);
        cmd.Parameters.AddWithValue("expected", expectedRowVersion);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public Task<IReadOnlyList<ClinicalImageMetadataRecord>> ListImagesAsync(Guid patientId, CancellationToken ct) =>
        ReadListAsync($"SELECT {ImageColumns} FROM clinical.clinical_image WHERE patient_id=@id ORDER BY uploaded_utc, image_id;", patientId, MapImage, ct);

    public Task<ClinicalImageMetadataRecord?> FindImageAsync(Guid imageId, CancellationToken ct) =>
        ReadSingleAsync($"SELECT {ImageColumns} FROM clinical.clinical_image WHERE image_id=@id;", imageId, MapImage, ct);

    public async Task<bool> TryInsertImageAsync(ClinicalImageMetadataRecord image, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(InsertImageSql);
        AddImageCoreParams(cmd, image);
        AddImageMetaParams(cmd, image);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<bool> TryUpdateImageLinkAsync(Guid imageId, Guid? visitId, string reason, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(UpdateImageLinkSql);
        cmd.Parameters.AddWithValue("id", imageId);
        cmd.Parameters.AddWithValue("visit", NpgsqlDbType.Uuid, (object?)visitId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("reason", reason);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    private async Task<IReadOnlyList<T>> ReadListAsync<T>(string sql, Guid id, Func<NpgsqlDataReader, T> map, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(sql);
        cmd.Parameters.AddWithValue("id", id);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var rows = new List<T>();
        while (await reader.ReadAsync(ct)) rows.Add(map(reader));
        return rows;
    }

    private async Task<T?> ReadSingleAsync<T>(string sql, Guid id, Func<NpgsqlDataReader, T> map, CancellationToken ct) where T : class
    {
        await using var cmd = scope.CreateCommand(sql);
        cmd.Parameters.AddWithValue("id", id);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? map(reader) : null;
    }

    private static void AddHistoryCoreParams(NpgsqlCommand cmd, MedicalHistoryEntryRecord e)
    {
        cmd.Parameters.AddWithValue("id", e.EntryId);
        cmd.Parameters.AddWithValue("patient", e.PatientId);
        cmd.Parameters.AddWithValue("category", e.Category);
        cmd.Parameters.AddWithValue("status", e.Status);
        cmd.Parameters.AddWithValue("summary", e.Summary);
        cmd.Parameters.AddWithValue("source", e.Source);
    }

    private static void AddHistoryMetaParams(NpgsqlCommand cmd, MedicalHistoryEntryRecord e)
    {
        cmd.Parameters.AddWithValue("observed", NpgsqlDbType.Date, (object?)e.ObservedDate ?? DBNull.Value);
        cmd.Parameters.AddWithValue("reason", NpgsqlDbType.Text, (object?)e.ReasonIfUnknown ?? DBNull.Value);
        cmd.Parameters.AddWithValue("reconciles", NpgsqlDbType.Uuid, (object?)e.ReconcilesEntryId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("actor", e.RecordedByAccountId);
        cmd.Parameters.AddWithValue("recorded", e.RecordedUtc);
    }

    private static void AddChartCoreParams(NpgsqlCommand cmd, DentalChartEntryRecord e)
    {
        cmd.Parameters.AddWithValue("id", e.EntryId);
        cmd.Parameters.AddWithValue("patient", e.PatientId);
        cmd.Parameters.AddWithValue("tooth", e.FdiToothNumber);
        cmd.Parameters.AddWithValue("primary", e.IsPrimaryTooth);
        cmd.Parameters.AddWithValue("surface", e.Surface);
        cmd.Parameters.AddWithValue("kind", e.FindingKind);
    }

    private static void AddChartMetaParams(NpgsqlCommand cmd, DentalChartEntryRecord e)
    {
        cmd.Parameters.AddWithValue("label", e.FindingLabel);
        cmd.Parameters.AddWithValue("notes", e.Notes);
        cmd.Parameters.AddWithValue("corrects", NpgsqlDbType.Uuid, (object?)e.CorrectsEntryId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("reason", NpgsqlDbType.Text, (object?)e.CorrectionReason ?? DBNull.Value);
        cmd.Parameters.AddWithValue("actor", e.RecordedByAccountId);
        cmd.Parameters.AddWithValue("recorded", e.RecordedUtc);
    }

    private static void AddVisitCoreParams(NpgsqlCommand cmd, ClinicalVisitRecord v)
    {
        cmd.Parameters.AddWithValue("id", v.VisitId);
        cmd.Parameters.AddWithValue("patient", v.PatientId);
        cmd.Parameters.AddWithValue("appointment", NpgsqlDbType.Uuid, (object?)v.AppointmentId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("status", v.Status);
        cmd.Parameters.AddWithValue("diagnosis", v.Diagnosis);
        cmd.Parameters.AddWithValue("summary", v.TreatmentSummary);
        cmd.Parameters.AddWithValue("notes", v.ClinicalNotes);
    }

    private static void AddVisitMetaParams(NpgsqlCommand cmd, ClinicalVisitRecord v)
    {
        cmd.Parameters.AddWithValue("provenance", NpgsqlDbType.Text, (object?)v.PaperProvenance ?? DBNull.Value);
        cmd.Parameters.AddWithValue("paperDate", NpgsqlDbType.Date, (object?)v.PaperRecordedDate ?? DBNull.Value);
        cmd.Parameters.AddWithValue("amends", NpgsqlDbType.Uuid, (object?)v.AmendsVisitId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("amendReason", NpgsqlDbType.Text, (object?)v.AmendmentReason ?? DBNull.Value);
        cmd.Parameters.AddWithValue("author", v.AuthorAccountId);
        cmd.Parameters.AddWithValue("created", v.CreatedUtc);
        cmd.Parameters.AddWithValue("finalized", NpgsqlDbType.TimestampTz, (object?)v.FinalizedUtc ?? DBNull.Value);
        cmd.Parameters.AddWithValue("version", v.RowVersion);
    }

    private static void AddImageCoreParams(NpgsqlCommand cmd, ClinicalImageMetadataRecord i)
    {
        cmd.Parameters.AddWithValue("id", i.ImageId);
        cmd.Parameters.AddWithValue("patient", i.PatientId);
        cmd.Parameters.AddWithValue("visit", NpgsqlDbType.Uuid, (object?)i.VisitId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("modality", i.Modality);
        cmd.Parameters.AddWithValue("contentType", i.ContentType);
        cmd.Parameters.AddWithValue("length", i.ByteLength);
    }

    private static void AddImageMetaParams(NpgsqlCommand cmd, ClinicalImageMetadataRecord i)
    {
        cmd.Parameters.AddWithValue("sha256", i.Sha256Hex);
        cmd.Parameters.AddWithValue("presentation", i.IsForPresentation);
        cmd.Parameters.AddWithValue("storageKey", i.SyntheticStorageKey);
        cmd.Parameters.AddWithValue("reason", NpgsqlDbType.Text, (object?)i.LinkCorrectionReason ?? DBNull.Value);
        cmd.Parameters.AddWithValue("uploader", i.UploadedByAccountId);
        cmd.Parameters.AddWithValue("uploaded", i.UploadedUtc);
    }

    private static MedicalHistoryEntryRecord MapHistory(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5),
        r.IsDBNull(6) ? null : r.GetFieldValue<DateOnly>(6), r.IsDBNull(7) ? null : r.GetString(7),
        r.IsDBNull(8) ? null : r.GetGuid(8), r.GetGuid(9), r.GetFieldValue<DateTimeOffset>(10));

    private static DentalChartEntryRecord MapChart(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.GetBoolean(3), r.GetString(4), r.GetString(5),
        r.GetString(6), r.GetString(7), r.IsDBNull(8) ? null : r.GetGuid(8),
        r.IsDBNull(9) ? null : r.GetString(9), r.GetGuid(10), r.GetFieldValue<DateTimeOffset>(11));

    private static ClinicalVisitRecord MapVisit(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.IsDBNull(2) ? null : r.GetGuid(2), r.GetString(3), r.GetString(4),
        r.GetString(5), r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7),
        r.IsDBNull(8) ? null : r.GetFieldValue<DateOnly>(8), r.IsDBNull(9) ? null : r.GetGuid(9),
        r.IsDBNull(10) ? null : r.GetString(10), r.GetGuid(11), r.GetFieldValue<DateTimeOffset>(12),
        r.IsDBNull(13) ? null : r.GetFieldValue<DateTimeOffset>(13), r.GetInt64(14));

    private static TreatmentPlanRecord MapPlan(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.GetString(2),
        JsonSerializer.Deserialize<TreatmentPlanStepRecord[]>(r.GetString(3)) ?? [],
        r.GetGuid(4), r.GetFieldValue<DateTimeOffset>(5), r.GetInt64(6));

    private static ClinicalImageMetadataRecord MapImage(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.IsDBNull(2) ? null : r.GetGuid(2), r.GetString(3), r.GetString(4),
        r.GetInt64(5), r.GetString(6), r.GetBoolean(7), r.GetString(8),
        r.IsDBNull(9) ? null : r.GetString(9), r.GetGuid(10), r.GetFieldValue<DateTimeOffset>(11));
}

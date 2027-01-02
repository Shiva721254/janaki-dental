using System.Globalization;
using System.Text.Json;
using Janaki.Contracts;
using Npgsql;
using NpgsqlTypes;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresBillingRepository(PostgresClinicTransactionScope scope) : IBillingRepository
{
    private const string InvoiceColumns = "invoice_id, patient_id, visit_id, serial_number, status, lines_json, subtotal_npr, discount_total_npr, net_total_npr, notes, created_by_account_id, created_utc, issued_utc, row_version";
    private const string PaymentColumns = "payment_id, operation_id, payload_hash, invoice_id, patient_id, method, amount_npr, status, is_overpayment_hold, reference, destination_label, evidence_note, recorded_by_account_id, recorded_utc, reconciled_by_account_id, reconciled_utc";
    private const string PaymentSelect = $"""
        SELECT {PaymentColumns},
            (SELECT COALESCE(SUM(a.amount_npr), 0) FROM billing.billing_adjustment a
             WHERE a.target_payment_id = p.payment_id AND a.adjustment_type = 'reversal' AND a.status = 'approved') AS reversed_npr
        FROM billing.payment p
        """;
    private const string ListPaymentsByInvoicesSql = $"{PaymentSelect} WHERE p.invoice_id = ANY(@ids) ORDER BY p.recorded_utc, p.payment_id;";
    private const string ListPaymentsByRecordedDateSql = $"""
        {PaymentSelect}
        WHERE p.recorded_utc >= @start AND p.recorded_utc < @end
            AND EXISTS (SELECT 1 FROM billing.invoice i WHERE i.invoice_id = p.invoice_id AND i.status = 'issued')
        ORDER BY p.recorded_utc, p.payment_id;
        """;
    private const string AdjustmentColumns = "adjustment_id, invoice_id, target_payment_id, adjustment_type, amount_npr, reason, status, requested_by_account_id, requested_utc, decided_by_account_id, decided_utc, decision_note";

    private const string ListInvoicesByDateSql = """
        SELECT invoice_id, patient_id, visit_id, serial_number, status, lines_json, subtotal_npr, discount_total_npr, net_total_npr, notes, created_by_account_id, created_utc, issued_utc, row_version
        FROM billing.invoice
        WHERE COALESCE(issued_utc, created_utc) >= @start AND COALESCE(issued_utc, created_utc) < @end
        ORDER BY created_utc, invoice_id;
        """;

    private const string AllocateSerialSql = """
        INSERT INTO billing.invoice_serial_counter (clinic_date, last_seq)
        VALUES (@clinicDate, 1)
        ON CONFLICT (clinic_date) DO UPDATE
        SET last_seq = billing.invoice_serial_counter.last_seq + 1
        RETURNING last_seq;
        """;

    private const string InsertInvoiceSql = """
        INSERT INTO billing.invoice (invoice_id, patient_id, visit_id, serial_number, status, lines_json, subtotal_npr, discount_total_npr, net_total_npr, notes, created_by_account_id, created_utc, issued_utc, row_version)
        VALUES (@id, @patient, @visit, @serial, @status, @lines, @subtotal, @discount, @net, @notes, @creator, @created, @issued, @version)
        ON CONFLICT (invoice_id) DO NOTHING;
        """;

    private const string UpdateInvoiceSql = """
        UPDATE billing.invoice
        SET serial_number=@serial, status=@status, lines_json=@lines, subtotal_npr=@subtotal,
            discount_total_npr=@discount, net_total_npr=@net, notes=@notes, issued_utc=@issued, row_version=@version
        WHERE invoice_id=@id AND row_version=@expected;
        """;

    private const string InsertPaymentSql = """
        INSERT INTO billing.payment (payment_id, operation_id, payload_hash, invoice_id, patient_id, method, amount_npr, status, is_overpayment_hold, reference, destination_label, evidence_note, recorded_by_account_id, recorded_utc, reconciled_by_account_id, reconciled_utc)
        VALUES (@id, @operationId, @payloadHash, @invoiceId, @patientId, @method, @amount, @status, @overpay, @reference, @destination, @evidence, @recordedBy, @recordedUtc, @reconciledBy, @reconciledUtc)
        ON CONFLICT DO NOTHING;
        """;

    private const string UpdatePaymentStatusSql = """
        UPDATE billing.payment
        SET status=@newStatus, reconciled_by_account_id=@actor, reconciled_utc=@utcNow,
            evidence_note=COALESCE(@note, evidence_note)
        WHERE payment_id=@id AND status=@expectedStatus;
        """;

    private const string InsertAdjustmentSql = """
        INSERT INTO billing.billing_adjustment (adjustment_id, invoice_id, target_payment_id, adjustment_type, amount_npr, reason, status, requested_by_account_id, requested_utc, decided_by_account_id, decided_utc, decision_note)
        VALUES (@id, @invoiceId, @targetPaymentId, @type, @amount, @reason, @status, @requestedBy, @requestedUtc, @decidedBy, @decidedUtc, @decisionNote)
        ON CONFLICT (adjustment_id) DO NOTHING;
        """;

    private const string DecideAdjustmentSql = """
        UPDATE billing.billing_adjustment
        SET status=@newStatus, decided_by_account_id=@decidedBy, decided_utc=@decidedUtc, decision_note=@note
        WHERE adjustment_id=@id AND status=@pendingStatus;
        """;

    public Task<InvoiceRecord?> FindInvoiceAsync(Guid invoiceId, CancellationToken ct) =>
        ReadSingleAsync($"SELECT {InvoiceColumns} FROM billing.invoice WHERE invoice_id=@id;", invoiceId, MapInvoice, ct);

    public async Task<InvoiceRecord?> FindInvoiceForUpdateAsync(Guid invoiceId, CancellationToken ct)
    {
        await using var cmd = scope.CreateRequiredCommand($"SELECT {InvoiceColumns} FROM billing.invoice WHERE invoice_id=@id FOR UPDATE;");
        cmd.Parameters.AddWithValue("id", invoiceId);
        return (await ReadRowsAsync(cmd, MapInvoice, ct)).SingleOrDefault();
    }

    public Task<IReadOnlyList<InvoiceRecord>> ListInvoicesByPatientAsync(Guid patientId, CancellationToken ct) =>
        ReadListAsync($"SELECT {InvoiceColumns} FROM billing.invoice WHERE patient_id=@id ORDER BY created_utc, invoice_id;", patientId, MapInvoice, ct);

    public async Task<IReadOnlyList<InvoiceRecord>> ListInvoicesByDateAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(ListInvoicesByDateSql);
        cmd.Parameters.AddWithValue("start", startUtc);
        cmd.Parameters.AddWithValue("end", endUtc);
        return await ReadRowsAsync(cmd, MapInvoice, ct);
    }

    public async Task<string> AllocateNextInvoiceSerialAsync(DateOnly clinicDate, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(AllocateSerialSql);
        cmd.Parameters.AddWithValue("clinicDate", NpgsqlDbType.Date, clinicDate);
        var seq = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        return $"JDC-SYN-{clinicDate:yyyyMMdd}-{seq:D4}";
    }

    public async Task<bool> TryInsertInvoiceAsync(InvoiceRecord invoice, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(InsertInvoiceSql);
        AddInvoiceCoreParams(cmd, invoice);
        AddInvoiceMetaParams(cmd, invoice);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<bool> TryUpdateInvoiceAsync(InvoiceRecord invoice, long expectedRowVersion, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(UpdateInvoiceSql);
        AddInvoiceUpdateParams(cmd, invoice);
        cmd.Parameters.AddWithValue("expected", expectedRowVersion);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public Task<PaymentRecord?> FindPaymentAsync(Guid paymentId, CancellationToken ct) =>
        ReadSingleAsync($"{PaymentSelect} WHERE p.payment_id=@id;", paymentId, MapPayment, ct);

    public Task<PaymentRecord?> FindPaymentByOperationIdAsync(Guid operationId, CancellationToken ct) =>
        ReadSingleAsync($"{PaymentSelect} WHERE p.operation_id=@id;", operationId, MapPayment, ct);

    public Task<IReadOnlyList<PaymentRecord>> ListPaymentsByInvoiceAsync(Guid invoiceId, CancellationToken ct) =>
        ReadListAsync($"{PaymentSelect} WHERE p.invoice_id=@id ORDER BY p.recorded_utc, p.payment_id;", invoiceId, MapPayment, ct);

    public async Task<IReadOnlyList<PaymentRecord>> ListPaymentsByInvoicesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(ListPaymentsByInvoicesSql);
        cmd.Parameters.AddWithValue("ids", invoiceIds.ToArray());
        return await ReadRowsAsync(cmd, MapPayment, ct);
    }

    public async Task<IReadOnlyList<PaymentRecord>> ListPaymentsByRecordedDateAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(ListPaymentsByRecordedDateSql);
        cmd.Parameters.AddWithValue("start", startUtc);
        cmd.Parameters.AddWithValue("end", endUtc);
        return await ReadRowsAsync(cmd, MapPayment, ct);
    }

    public async Task<bool> TryInsertPaymentAsync(PaymentRecord payment, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(InsertPaymentSql);
        AddPaymentCoreParams(cmd, payment);
        AddPaymentMetaParams(cmd, payment);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<bool> TryUpdatePaymentStatusAsync(
        Guid paymentId, string expectedStatus, string newStatus, Guid actorId, DateTimeOffset utcNow, string? note, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(UpdatePaymentStatusSql);
        cmd.Parameters.AddWithValue("id", paymentId);
        cmd.Parameters.AddWithValue("expectedStatus", expectedStatus);
        cmd.Parameters.AddWithValue("newStatus", newStatus);
        cmd.Parameters.AddWithValue("actor", actorId);
        cmd.Parameters.AddWithValue("utcNow", utcNow);
        cmd.Parameters.AddWithValue("note", NpgsqlDbType.Text, (object?)note ?? DBNull.Value);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public Task<BillingAdjustmentRecord?> FindAdjustmentAsync(Guid adjustmentId, CancellationToken ct) =>
        ReadSingleAsync($"SELECT {AdjustmentColumns} FROM billing.billing_adjustment WHERE adjustment_id=@id;", adjustmentId, MapAdjustment, ct);

    public Task<IReadOnlyList<BillingAdjustmentRecord>> ListAdjustmentsByInvoiceAsync(Guid invoiceId, CancellationToken ct) =>
        ReadListAsync($"SELECT {AdjustmentColumns} FROM billing.billing_adjustment WHERE invoice_id=@id ORDER BY requested_utc, adjustment_id;", invoiceId, MapAdjustment, ct);

    public async Task<bool> TryInsertAdjustmentAsync(BillingAdjustmentRecord adjustment, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(InsertAdjustmentSql);
        AddAdjustmentCoreParams(cmd, adjustment);
        AddAdjustmentMetaParams(cmd, adjustment);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<bool> TryDecideAdjustmentAsync(
        Guid adjustmentId, string newStatus, Guid decidedBy, DateTimeOffset decidedUtc, string note, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(DecideAdjustmentSql);
        cmd.Parameters.AddWithValue("id", adjustmentId);
        cmd.Parameters.AddWithValue("newStatus", newStatus);
        cmd.Parameters.AddWithValue("decidedBy", decidedBy);
        cmd.Parameters.AddWithValue("decidedUtc", decidedUtc);
        cmd.Parameters.AddWithValue("note", note);
        cmd.Parameters.AddWithValue("pendingStatus", BillingAdjustmentStatus.PendingApproval);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    private async Task<IReadOnlyList<T>> ReadListAsync<T>(string sql, Guid id, Func<NpgsqlDataReader, T> map, CancellationToken ct)
    {
        await using var cmd = scope.CreateCommand(sql);
        cmd.Parameters.AddWithValue("id", id);
        return await ReadRowsAsync(cmd, map, ct);
    }

    private static async Task<IReadOnlyList<T>> ReadRowsAsync<T>(NpgsqlCommand cmd, Func<NpgsqlDataReader, T> map, CancellationToken ct)
    {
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

    private static void AddInvoiceCoreParams(NpgsqlCommand cmd, InvoiceRecord i)
    {
        cmd.Parameters.AddWithValue("id", i.InvoiceId);
        cmd.Parameters.AddWithValue("patient", i.PatientId);
        cmd.Parameters.AddWithValue("visit", NpgsqlDbType.Uuid, (object?)i.VisitId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("serial", NpgsqlDbType.Text, (object?)i.SerialNumber ?? DBNull.Value);
        cmd.Parameters.AddWithValue("status", i.Status);
        cmd.Parameters.AddWithValue("lines", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(i.Lines));
        cmd.Parameters.AddWithValue("subtotal", i.SubtotalNpr);
    }

    private static void AddInvoiceMetaParams(NpgsqlCommand cmd, InvoiceRecord i)
    {
        cmd.Parameters.AddWithValue("discount", i.DiscountTotalNpr);
        cmd.Parameters.AddWithValue("net", i.NetTotalNpr);
        cmd.Parameters.AddWithValue("notes", NpgsqlDbType.Text, (object?)i.Notes ?? DBNull.Value);
        cmd.Parameters.AddWithValue("creator", i.CreatedByAccountId);
        cmd.Parameters.AddWithValue("created", i.CreatedUtc);
        cmd.Parameters.AddWithValue("issued", NpgsqlDbType.TimestampTz, (object?)i.IssuedUtc ?? DBNull.Value);
        cmd.Parameters.AddWithValue("version", i.RowVersion);
    }

    private static void AddInvoiceUpdateParams(NpgsqlCommand cmd, InvoiceRecord i)
    {
        cmd.Parameters.AddWithValue("id", i.InvoiceId);
        cmd.Parameters.AddWithValue("serial", NpgsqlDbType.Text, (object?)i.SerialNumber ?? DBNull.Value);
        cmd.Parameters.AddWithValue("status", i.Status);
        cmd.Parameters.AddWithValue("lines", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(i.Lines));
        cmd.Parameters.AddWithValue("subtotal", i.SubtotalNpr);
        cmd.Parameters.AddWithValue("discount", i.DiscountTotalNpr);
        cmd.Parameters.AddWithValue("net", i.NetTotalNpr);
        cmd.Parameters.AddWithValue("notes", NpgsqlDbType.Text, (object?)i.Notes ?? DBNull.Value);
        cmd.Parameters.AddWithValue("issued", NpgsqlDbType.TimestampTz, (object?)i.IssuedUtc ?? DBNull.Value);
        cmd.Parameters.AddWithValue("version", i.RowVersion);
    }

    private static void AddPaymentCoreParams(NpgsqlCommand cmd, PaymentRecord p)
    {
        cmd.Parameters.AddWithValue("id", p.PaymentId);
        cmd.Parameters.AddWithValue("operationId", p.OperationId);
        cmd.Parameters.AddWithValue("payloadHash", p.PayloadHash);
        cmd.Parameters.AddWithValue("invoiceId", p.InvoiceId);
        cmd.Parameters.AddWithValue("patientId", p.PatientId);
        cmd.Parameters.AddWithValue("method", p.Method);
        cmd.Parameters.AddWithValue("amount", p.AmountNpr);
        cmd.Parameters.AddWithValue("status", p.Status);
    }

    private static void AddPaymentMetaParams(NpgsqlCommand cmd, PaymentRecord p)
    {
        cmd.Parameters.AddWithValue("overpay", p.IsOverpaymentHold);
        cmd.Parameters.AddWithValue("reference", NpgsqlDbType.Text, (object?)p.Reference ?? DBNull.Value);
        cmd.Parameters.AddWithValue("destination", NpgsqlDbType.Text, (object?)p.DestinationLabel ?? DBNull.Value);
        cmd.Parameters.AddWithValue("evidence", NpgsqlDbType.Text, (object?)p.EvidenceNote ?? DBNull.Value);
        cmd.Parameters.AddWithValue("recordedBy", p.RecordedByAccountId);
        cmd.Parameters.AddWithValue("recordedUtc", p.RecordedUtc);
        cmd.Parameters.AddWithValue("reconciledBy", NpgsqlDbType.Uuid, (object?)p.ReconciledByAccountId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("reconciledUtc", NpgsqlDbType.TimestampTz, (object?)p.ReconciledUtc ?? DBNull.Value);
    }

    private static void AddAdjustmentCoreParams(NpgsqlCommand cmd, BillingAdjustmentRecord a)
    {
        cmd.Parameters.AddWithValue("id", a.AdjustmentId);
        cmd.Parameters.AddWithValue("invoiceId", a.InvoiceId);
        cmd.Parameters.AddWithValue("targetPaymentId", NpgsqlDbType.Uuid, (object?)a.TargetPaymentId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("type", a.AdjustmentType);
        cmd.Parameters.AddWithValue("amount", a.AmountNpr);
        cmd.Parameters.AddWithValue("reason", a.Reason);
    }

    private static void AddAdjustmentMetaParams(NpgsqlCommand cmd, BillingAdjustmentRecord a)
    {
        cmd.Parameters.AddWithValue("status", a.Status);
        cmd.Parameters.AddWithValue("requestedBy", a.RequestedByAccountId);
        cmd.Parameters.AddWithValue("requestedUtc", a.RequestedUtc);
        cmd.Parameters.AddWithValue("decidedBy", NpgsqlDbType.Uuid, (object?)a.DecidedByAccountId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("decidedUtc", NpgsqlDbType.TimestampTz, (object?)a.DecidedUtc ?? DBNull.Value);
        cmd.Parameters.AddWithValue("decisionNote", NpgsqlDbType.Text, (object?)a.DecisionNote ?? DBNull.Value);
    }

    private static InvoiceRecord MapInvoice(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.IsDBNull(2) ? null : r.GetGuid(2), r.IsDBNull(3) ? null : r.GetString(3),
        r.GetString(4), JsonSerializer.Deserialize<InvoiceLineItemRecord[]>(r.GetString(5)) ?? [],
        r.GetDecimal(6), r.GetDecimal(7), r.GetDecimal(8), r.IsDBNull(9) ? null : r.GetString(9),
        r.GetGuid(10), r.GetFieldValue<DateTimeOffset>(11), r.IsDBNull(12) ? null : r.GetFieldValue<DateTimeOffset>(12), r.GetInt64(13));

    private static PaymentRecord MapPayment(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetGuid(3), r.GetGuid(4), r.GetString(5),
        r.GetDecimal(6), r.GetString(7), r.GetBoolean(8), r.IsDBNull(9) ? null : r.GetString(9),
        r.IsDBNull(10) ? null : r.GetString(10), r.IsDBNull(11) ? null : r.GetString(11),
        r.GetGuid(12), r.GetFieldValue<DateTimeOffset>(13), r.IsDBNull(14) ? null : r.GetGuid(14),
        r.IsDBNull(15) ? null : r.GetFieldValue<DateTimeOffset>(15))
    {
        ReversedNpr = r.GetDecimal(16)
    };

    private static BillingAdjustmentRecord MapAdjustment(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.IsDBNull(2) ? null : r.GetGuid(2), r.GetString(3), r.GetDecimal(4),
        r.GetString(5), r.GetString(6), r.GetGuid(7), r.GetFieldValue<DateTimeOffset>(8),
        r.IsDBNull(9) ? null : r.GetGuid(9), r.IsDBNull(10) ? null : r.GetFieldValue<DateTimeOffset>(10),
        r.IsDBNull(11) ? null : r.GetString(11));
}

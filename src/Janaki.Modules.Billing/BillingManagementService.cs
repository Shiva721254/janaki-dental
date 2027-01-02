using Janaki.Contracts;

namespace Janaki.Modules.Billing;

internal sealed class BillingManagementService(
    IBillingRepository repository,
    IPatientSummaryPort patients,
    BillingAuthorizationGuard guard,
    BillingAdjustmentProcessor adjustments,
    BillingExportService exports,
    IClinicTransactionScope transaction,
    IClinicClock clock) : IBillingManagementPort
{
    public async Task<IReadOnlyList<InvoiceDto>> ListPatientInvoicesAsync(
        Guid actorAccountId, Guid patientId, CancellationToken ct)
    {
        await guard.RequireAnyPermissionAsync(
            actorAccountId, ClinicPermissions.BillingPaymentWrite, ClinicPermissions.BillingDiscountOrReversal,
            "billing.invoice.list", patientId.ToString(), ct);
        var invoices = await repository.ListInvoicesByPatientAsync(patientId, ct);
        var result = await exports.BuildInvoiceDtosAsync(invoices, ct);
        await guard.AuditAsync(actorAccountId, "billing.invoice.list", "patient", patientId.ToString(), "allowed", ct);
        return result;
    }

    public async Task<InvoiceDto?> GetInvoiceAsync(Guid actorAccountId, Guid invoiceId, CancellationToken ct)
    {
        await guard.RequireAnyPermissionAsync(
            actorAccountId, ClinicPermissions.BillingPaymentWrite, ClinicPermissions.BillingDiscountOrReversal,
            "billing.invoice.read", invoiceId.ToString(), ct);
        var invoice = await repository.FindInvoiceAsync(invoiceId, ct);
        await guard.AuditAsync(actorAccountId, "billing.invoice.read", "invoice", invoiceId.ToString(),
            invoice is null ? "not_found" : "allowed", ct);
        return invoice is null ? null : await BuildInvoiceDtoAsync(invoice, ct);
    }

    public async Task<BillingMutationResult<InvoiceDto>> CreateInvoiceAsync(
        Guid actorAccountId, CreateInvoiceRequest request, CancellationToken ct)
    {
        await guard.RequirePermissionAsync(
            actorAccountId, ClinicPermissions.BillingPaymentWrite, "billing.invoice.create", request.InvoiceId.ToString(), ct);
        var lines = BillingMoneyRules.TryBuildLines(request.Lines);
        if (request.InvoiceId == Guid.Empty || lines is null)
        {
            return await FinishInvoiceAsync(actorAccountId, "billing.invoice.create", request.InvoiceId, "invalid_invoice", null, ct);
        }
        return await CreateVerifiedInvoiceAsync(actorAccountId, request, lines, ct);
    }

    public async Task<BillingMutationResult<InvoiceDto>> IssueInvoiceAsync(
        Guid actorAccountId, Guid invoiceId, IssueInvoiceRequest request, CancellationToken ct)
    {
        await guard.RequirePermissionAsync(
            actorAccountId, ClinicPermissions.BillingPaymentWrite, "billing.invoice.issue", invoiceId.ToString(), ct);
        return await transaction.ExecuteAsync(token => IssueLockedInvoiceAsync(actorAccountId, invoiceId, request, token), ct);
    }

    private async Task<BillingMutationResult<InvoiceDto>> IssueLockedInvoiceAsync(
        Guid actorAccountId, Guid invoiceId, IssueInvoiceRequest request, CancellationToken ct)
    {
        var invoice = await repository.FindInvoiceForUpdateAsync(invoiceId, ct);
        if (invoice is null)
        {
            return await FinishInvoiceAsync(actorAccountId, "billing.invoice.issue", invoiceId, "not_found", null, ct);
        }
        return await IssueFoundInvoiceAsync(actorAccountId, invoice, request, ct);
    }

    public async Task<BillingMutationResult<PaymentDto>> RecordPaymentAsync(
        Guid actorAccountId, RecordPaymentRequest request, CancellationToken ct)
    {
        await guard.RequirePermissionAsync(
            actorAccountId, ClinicPermissions.BillingPaymentWrite, "billing.payment.record", request.PaymentId.ToString(), ct);
        return await transaction.ExecuteAsync(token => RecordLockedPaymentAsync(actorAccountId, request, token), ct);
    }

    // The lock makes concurrent payments wait, so each one sees the amount that is really still due.
    private async Task<BillingMutationResult<PaymentDto>> RecordLockedPaymentAsync(
        Guid actorAccountId, RecordPaymentRequest request, CancellationToken ct)
    {
        var invoice = await repository.FindInvoiceForUpdateAsync(request.InvoiceId, ct);
        var replay = await TryHandleIdempotencyAsync(actorAccountId, request, ct);
        if (replay is not null) return replay;
        var error = ValidatePaymentRequest(request) ?? ValidatePayableInvoice(invoice);
        if (error is not null)
        {
            return await FinishPaymentAsync(actorAccountId, "billing.payment.record", request.PaymentId, error, null, ct);
        }
        return await PersistPaymentAsync(actorAccountId, invoice!, request, ct);
    }

    public async Task<BillingMutationResult<PaymentDto>> ReconcilePendingPaymentAsync(
        Guid actorAccountId, Guid paymentId, ReconcilePaymentRequest request, CancellationToken ct)
    {
        await guard.RequirePermissionAsync(
            actorAccountId, ClinicPermissions.BillingPaymentWrite, "billing.payment.reconcile", paymentId.ToString(), ct);
        var payment = await repository.FindPaymentAsync(paymentId, ct);
        if (payment is null)
        {
            return await FinishPaymentAsync(actorAccountId, "billing.payment.reconcile", paymentId, "not_found", null, ct);
        }
        return await transaction.ExecuteAsync(token => ReconcileLockedPaymentAsync(actorAccountId, payment, request, token), ct);
    }

    private async Task<BillingMutationResult<PaymentDto>> ReconcileLockedPaymentAsync(
        Guid actorAccountId, PaymentRecord payment, ReconcilePaymentRequest request, CancellationToken ct)
    {
        await repository.FindInvoiceForUpdateAsync(payment.InvoiceId, ct);
        var current = await repository.FindPaymentAsync(payment.PaymentId, ct);
        return await ReconcileFoundPaymentAsync(actorAccountId, current!, request, ct);
    }

    public Task<BillingMutationResult<BillingAdjustmentDto>> RequestAdjustmentAsync(
        Guid actorAccountId, RequestBillingAdjustmentRequest request, CancellationToken ct) =>
        adjustments.RequestAsync(actorAccountId, request, ct);

    public Task<BillingMutationResult<BillingAdjustmentDto>> DecideAdjustmentAsync(
        Guid actorAccountId, Guid adjustmentId, DecideBillingAdjustmentRequest request, CancellationToken ct) =>
        adjustments.DecideAsync(actorAccountId, adjustmentId, request, ct);

    public async Task<InvoiceReceiptDto?> GetReceiptAsync(Guid actorAccountId, Guid invoiceId, CancellationToken ct)
    {
        await guard.RequireAnyPermissionAsync(
            actorAccountId, ClinicPermissions.BillingPaymentWrite, ClinicPermissions.BillingDiscountOrReversal,
            "billing.receipt.read", invoiceId.ToString(), ct);
        var invoice = await repository.FindInvoiceAsync(invoiceId, ct);
        if (invoice is null) return null;
        return await BuildReceiptAsync(actorAccountId, invoice, ct);
    }

    public Task<BillingDailySummaryDto> GetDailySummaryAsync(
        Guid actorAccountId, DateOnly clinicDate, CancellationToken ct) =>
        exports.GetDailySummaryAsync(actorAccountId, clinicDate, ct);

    public Task<BillingRangeReportDto> GetDateRangeReportAsync(
        Guid actorAccountId, DateOnly fromDate, DateOnly toDate, CancellationToken ct) =>
        exports.GetDateRangeReportAsync(actorAccountId, fromDate, toDate, ct);

    public Task<PatientStatementDto> GetPatientStatementAsync(
        Guid actorAccountId, Guid patientId, CancellationToken ct) =>
        exports.GetPatientStatementAsync(actorAccountId, patientId, ct);

    public Task<ProtectedExportManifestDto> BuildProtectedExportManifestAsync(
        Guid actorAccountId, string stepUpMfaCode, CancellationToken ct) =>
        exports.BuildProtectedExportManifestAsync(actorAccountId, stepUpMfaCode, ct);

    private async Task<BillingMutationResult<InvoiceDto>> CreateVerifiedInvoiceAsync(
        Guid actorAccountId, CreateInvoiceRequest request, IReadOnlyList<InvoiceLineItemRecord> lines, CancellationToken ct)
    {
        var patient = await patients.FindAsync(actorAccountId, request.PatientId, ct);
        if (patient is not { IsActive: true })
        {
            return await FinishInvoiceAsync(actorAccountId, "billing.invoice.create", request.InvoiceId, "patient_not_found", null, ct);
        }
        var record = BuildNewInvoice(actorAccountId, request, lines);
        var saved = await repository.TryInsertInvoiceAsync(record, ct);
        var dto = saved ? BillingMoneyRules.BuildInvoiceDto(record, []) : null;
        return await FinishInvoiceAsync(actorAccountId, "billing.invoice.create", record.InvoiceId, saved ? "accepted" : "conflict", dto, ct);
    }

    private InvoiceRecord BuildNewInvoice(
        Guid actorAccountId, CreateInvoiceRequest request, IReadOnlyList<InvoiceLineItemRecord> lines)
    {
        var subtotal = BillingMoneyRules.RoundNpr(lines.Sum(l => l.LineTotalNpr));
        return new InvoiceRecord(
            request.InvoiceId, request.PatientId, request.VisitId, null, InvoiceStatus.Draft, lines,
            subtotal, 0m, subtotal, BillingMoneyRules.NormalizeOptional(request.Notes),
            actorAccountId, clock.UtcNow, null, 1);
    }

    private async Task<BillingMutationResult<InvoiceDto>> IssueFoundInvoiceAsync(
        Guid actorAccountId, InvoiceRecord invoice, IssueInvoiceRequest request, CancellationToken ct)
    {
        if (invoice.Status != InvoiceStatus.Draft)
        {
            return await FinishInvoiceAsync(actorAccountId, "billing.invoice.issue", invoice.InvoiceId, "invalid_state", null, ct);
        }
        if (invoice.RowVersion != request.ExpectedRowVersion)
        {
            return await FinishInvoiceAsync(actorAccountId, "billing.invoice.issue", invoice.InvoiceId, "conflict", null, ct);
        }
        return await AllocateAndIssueAsync(actorAccountId, invoice, request.ExpectedRowVersion, ct);
    }

    private async Task<BillingMutationResult<InvoiceDto>> AllocateAndIssueAsync(
        Guid actorAccountId, InvoiceRecord invoice, long expectedVersion, CancellationToken ct)
    {
        var clinicDate = DateOnly.FromDateTime(clock.ToClinicTime(clock.UtcNow).DateTime);
        var serial = await repository.AllocateNextInvoiceSerialAsync(clinicDate, ct);
        var updated = WithIssuedMetadata(invoice, serial);
        var saved = await repository.TryUpdateInvoiceAsync(updated, expectedVersion, ct);
        var dto = saved ? await BuildInvoiceDtoAsync(updated, ct) : null;
        return await FinishInvoiceAsync(actorAccountId, "billing.invoice.issue", invoice.InvoiceId, saved ? "accepted" : "conflict", dto, ct);
    }

    private InvoiceRecord WithIssuedMetadata(InvoiceRecord invoice, string serial) =>
        invoice with
        {
            SerialNumber = serial,
            Status = InvoiceStatus.Issued,
            IssuedUtc = clock.UtcNow,
            RowVersion = invoice.RowVersion + 1
        };

    private async Task<BillingMutationResult<PaymentDto>?> TryHandleIdempotencyAsync(
        Guid actorAccountId, RecordPaymentRequest request, CancellationToken ct)
    {
        var existing = await repository.FindPaymentByOperationIdAsync(request.OperationId, ct);
        if (existing is null) return null;
        var matched = IsSamePayment(existing, request);
        var outcome = matched ? "idempotent_replay" : "payload_hash_mismatch";
        var dto = matched ? BillingMoneyRules.ToPaymentDto(existing) : null;
        return await FinishPaymentAsync(actorAccountId, "billing.payment.record", existing.PaymentId, outcome, dto, ct);
    }

    // The sender computes the hash, so equal hashes alone do not prove that the payment is the same.
    private static bool IsSamePayment(PaymentRecord existing, RecordPaymentRequest request) =>
        string.Equals(existing.PayloadHash, request.PayloadHash, StringComparison.Ordinal)
        && existing.InvoiceId == request.InvoiceId
        && string.Equals(existing.Method, request.Method, StringComparison.Ordinal)
        && existing.AmountNpr == BillingMoneyRules.RoundNpr(request.AmountNpr)
        && string.Equals(existing.Reference, BillingMoneyRules.NormalizeOptional(request.Reference), StringComparison.Ordinal);

    private static string? ValidatePaymentRequest(RecordPaymentRequest request)
    {
        if (request.PaymentId == Guid.Empty || request.OperationId == Guid.Empty || string.IsNullOrWhiteSpace(request.PayloadHash))
        {
            return "invalid_payment";
        }
        if (BillingMoneyRules.RoundNpr(request.AmountNpr) <= 0m) return "invalid_amount";
        if (!BillingMoneyRules.IsValidPaymentMethod(request.Method)) return "invalid_payment_method";
        if (BillingMoneyRules.RequiresReference(request.Method) && string.IsNullOrWhiteSpace(request.Reference))
        {
            return "reference_required";
        }
        return null;
    }

    private static string? ValidatePayableInvoice(InvoiceRecord? invoice)
    {
        if (invoice is null) return "invoice_not_found";
        return invoice.Status == InvoiceStatus.Issued ? null : "invoice_not_issued";
    }

    private async Task<BillingMutationResult<PaymentDto>> PersistPaymentAsync(
        Guid actorAccountId, InvoiceRecord invoice, RecordPaymentRequest request, CancellationToken ct)
    {
        var existingPayments = await repository.ListPaymentsByInvoiceAsync(invoice.InvoiceId, ct);
        var confirmedDue = BillingMoneyRules.ComputeConfirmedDue(invoice, existingPayments);
        var record = BuildPaymentRecord(actorAccountId, invoice.PatientId, request, confirmedDue);
        var saved = await repository.TryInsertPaymentAsync(record, ct);
        var dto = saved ? BillingMoneyRules.ToPaymentDto(record) : null;
        return await FinishPaymentAsync(actorAccountId, "billing.payment.record", record.PaymentId, saved ? "accepted" : "conflict", dto, ct);
    }

    private PaymentRecord BuildPaymentRecord(
        Guid actorAccountId, Guid patientId, RecordPaymentRequest request, decimal confirmedDue)
    {
        var amount = BillingMoneyRules.RoundNpr(request.AmountNpr);
        var isOverpayment = amount > confirmedDue;
        var isImmediateCash = !isOverpayment && request.Method == PaymentMethod.Cash;
        var status = isImmediateCash ? PaymentStatus.Accepted : PaymentStatus.Pending;
        var now = clock.UtcNow;
        return new PaymentRecord(
            request.PaymentId, request.OperationId, request.PayloadHash, request.InvoiceId, patientId,
            request.Method, amount, status, isOverpayment, BillingMoneyRules.NormalizeOptional(request.Reference),
            BillingMoneyRules.NormalizeOptional(request.DestinationLabel), BillingMoneyRules.NormalizeOptional(request.EvidenceNote),
            actorAccountId, now, isImmediateCash ? actorAccountId : null, isImmediateCash ? now : null);
    }

    private async Task<BillingMutationResult<PaymentDto>> ReconcileFoundPaymentAsync(
        Guid actorAccountId, PaymentRecord payment, ReconcilePaymentRequest request, CancellationToken ct)
    {
        if (payment.Status != PaymentStatus.Pending)
        {
            return await FinishPaymentAsync(actorAccountId, "billing.payment.reconcile", payment.PaymentId, "invalid_state", null, ct);
        }
        if (request.Accept && await ExceedsConfirmedDueAsync(payment, ct))
        {
            return await FinishPaymentAsync(actorAccountId, "billing.payment.reconcile", payment.PaymentId,
                "overpayment_requires_review", BillingMoneyRules.ToPaymentDto(payment), ct);
        }
        return await PersistReconciliationAsync(actorAccountId, payment, request, ct);
    }

    private async Task<bool> ExceedsConfirmedDueAsync(PaymentRecord payment, CancellationToken ct)
    {
        var invoice = await repository.FindInvoiceAsync(payment.InvoiceId, ct);
        if (invoice is null || invoice.Status != InvoiceStatus.Issued) return true;
        var payments = await repository.ListPaymentsByInvoiceAsync(payment.InvoiceId, ct);
        return payment.AmountNpr > BillingMoneyRules.ComputeConfirmedDue(invoice, payments);
    }

    private async Task<BillingMutationResult<PaymentDto>> PersistReconciliationAsync(
        Guid actorAccountId, PaymentRecord payment, ReconcilePaymentRequest request, CancellationToken ct)
    {
        var newStatus = request.Accept ? PaymentStatus.Accepted : PaymentStatus.Rejected;
        var now = clock.UtcNow;
        var ok = await repository.TryUpdatePaymentStatusAsync(
            payment.PaymentId, PaymentStatus.Pending, newStatus, actorAccountId, now, request.Note, ct);
        var updated = payment with { Status = newStatus, ReconciledByAccountId = actorAccountId, ReconciledUtc = now };
        return await FinishPaymentAsync(actorAccountId, "billing.payment.reconcile", payment.PaymentId,
            ok ? "accepted" : "conflict", ok ? BillingMoneyRules.ToPaymentDto(updated) : null, ct);
    }

    private async Task<InvoiceReceiptDto> BuildReceiptAsync(Guid actorAccountId, InvoiceRecord invoice, CancellationToken ct)
    {
        var payments = await repository.ListPaymentsByInvoiceAsync(invoice.InvoiceId, ct);
        var adjList = await repository.ListAdjustmentsByInvoiceAsync(invoice.InvoiceId, ct);
        var isProvisional = invoice.Status != InvoiceStatus.Issued || payments.Any(p => p.Status == PaymentStatus.Pending);
        await guard.AuditAsync(actorAccountId, "billing.receipt.read", "invoice", invoice.InvoiceId.ToString(), "allowed", ct);
        return new InvoiceReceiptDto(
            BillingMoneyRules.BuildInvoiceDto(invoice, payments),
            payments.Select(BillingMoneyRules.ToPaymentDto).ToArray(),
            adjList.Select(BillingMoneyRules.ToAdjustmentDto).ToArray(),
            isProvisional, BillingMoneyRules.BuildReceiptNotice(isProvisional));
    }

    private async Task<InvoiceDto> BuildInvoiceDtoAsync(InvoiceRecord invoice, CancellationToken ct)
    {
        var payments = await repository.ListPaymentsByInvoiceAsync(invoice.InvoiceId, ct);
        return BillingMoneyRules.BuildInvoiceDto(invoice, payments);
    }

    private async Task<BillingMutationResult<InvoiceDto>> FinishInvoiceAsync(
        Guid actorAccountId, string action, Guid invoiceId, string outcome, InvoiceDto? data, CancellationToken ct)
    {
        await guard.AuditAsync(actorAccountId, action, "invoice", invoiceId.ToString(), outcome, ct);
        return new BillingMutationResult<InvoiceDto>(outcome, data);
    }

    private async Task<BillingMutationResult<PaymentDto>> FinishPaymentAsync(
        Guid actorAccountId, string action, Guid paymentId, string outcome, PaymentDto? data, CancellationToken ct)
    {
        await guard.AuditAsync(actorAccountId, action, "payment", paymentId.ToString(), outcome, ct);
        return new BillingMutationResult<PaymentDto>(outcome, data);
    }
}

using Janaki.Contracts;

namespace Janaki.Infrastructure.Persistence;

internal sealed class InMemoryClinicalRepository : IClinicalRepository
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, MedicalHistoryEntryRecord> _history = [];
    private readonly Dictionary<Guid, DentalChartEntryRecord> _chart = [];
    private readonly Dictionary<Guid, ClinicalVisitRecord> _visits = [];
    private readonly Dictionary<Guid, TreatmentPlanRecord> _plans = [];
    private readonly Dictionary<Guid, ClinicalImageMetadataRecord> _images = [];

    public Task<IReadOnlyList<MedicalHistoryEntryRecord>> ListMedicalHistoryAsync(Guid patientId, CancellationToken ct) =>
        ReadLocked<IReadOnlyList<MedicalHistoryEntryRecord>>(() => _history.Values.Where(h => h.PatientId == patientId).OrderBy(h => h.RecordedUtc).ToArray(), ct);

    public Task<MedicalHistoryEntryRecord?> FindMedicalHistoryAsync(Guid entryId, CancellationToken ct) =>
        ReadLocked(() => _history.GetValueOrDefault(entryId), ct);

    public Task<bool> TryInsertMedicalHistoryAsync(MedicalHistoryEntryRecord entry, CancellationToken ct) =>
        ReadLocked(() => _history.TryAdd(entry.EntryId, entry), ct);

    public Task<IReadOnlyList<DentalChartEntryRecord>> ListDentalChartAsync(Guid patientId, CancellationToken ct) =>
        ReadLocked<IReadOnlyList<DentalChartEntryRecord>>(() => _chart.Values.Where(c => c.PatientId == patientId).OrderBy(c => c.RecordedUtc).ToArray(), ct);

    public Task<DentalChartEntryRecord?> FindDentalChartEntryAsync(Guid entryId, CancellationToken ct) =>
        ReadLocked(() => _chart.GetValueOrDefault(entryId), ct);

    public Task<bool> TryInsertDentalChartEntryAsync(DentalChartEntryRecord entry, CancellationToken ct) =>
        ReadLocked(() => _chart.TryAdd(entry.EntryId, entry), ct);

    public Task<IReadOnlyList<ClinicalVisitRecord>> ListVisitsAsync(Guid patientId, CancellationToken ct) =>
        ReadLocked<IReadOnlyList<ClinicalVisitRecord>>(() => _visits.Values.Where(v => v.PatientId == patientId).OrderBy(v => v.CreatedUtc).ToArray(), ct);

    public Task<ClinicalVisitRecord?> FindVisitAsync(Guid visitId, CancellationToken ct) =>
        ReadLocked(() => _visits.GetValueOrDefault(visitId), ct);

    public Task<bool> TryInsertVisitAsync(ClinicalVisitRecord visit, CancellationToken ct) =>
        ReadLocked(() => _visits.TryAdd(visit.VisitId, visit), ct);

    public Task<bool> TryUpdateVisitAsync(ClinicalVisitRecord visit, long expectedRowVersion, CancellationToken ct) =>
        ReadLocked(() =>
        {
            if (!_visits.TryGetValue(visit.VisitId, out var current) || current.RowVersion != expectedRowVersion) return false;
            _visits[visit.VisitId] = visit;
            return true;
        }, ct);

    public Task<IReadOnlyList<TreatmentPlanRecord>> ListTreatmentPlansAsync(Guid patientId, CancellationToken ct) =>
        ReadLocked<IReadOnlyList<TreatmentPlanRecord>>(() => _plans.Values.Where(p => p.PatientId == patientId).OrderBy(p => p.CreatedUtc).ToArray(), ct);

    public Task<TreatmentPlanRecord?> FindTreatmentPlanAsync(Guid planId, CancellationToken ct) =>
        ReadLocked(() => _plans.GetValueOrDefault(planId), ct);

    public Task<bool> TryInsertTreatmentPlanAsync(TreatmentPlanRecord plan, CancellationToken ct) =>
        ReadLocked(() => _plans.TryAdd(plan.PlanId, plan), ct);

    public Task<bool> TryUpdateTreatmentPlanAsync(TreatmentPlanRecord plan, long expectedRowVersion, CancellationToken ct) =>
        ReadLocked(() =>
        {
            if (!_plans.TryGetValue(plan.PlanId, out var current) || current.RowVersion != expectedRowVersion) return false;
            _plans[plan.PlanId] = plan;
            return true;
        }, ct);

    public Task<IReadOnlyList<ClinicalImageMetadataRecord>> ListImagesAsync(Guid patientId, CancellationToken ct) =>
        ReadLocked<IReadOnlyList<ClinicalImageMetadataRecord>>(() => _images.Values.Where(i => i.PatientId == patientId).OrderBy(i => i.UploadedUtc).ToArray(), ct);

    public Task<ClinicalImageMetadataRecord?> FindImageAsync(Guid imageId, CancellationToken ct) =>
        ReadLocked(() => _images.GetValueOrDefault(imageId), ct);

    public Task<bool> TryInsertImageAsync(ClinicalImageMetadataRecord image, CancellationToken ct) =>
        ReadLocked(() => _images.TryAdd(image.ImageId, image), ct);

    public Task<bool> TryUpdateImageLinkAsync(Guid imageId, Guid? visitId, string reason, CancellationToken ct) =>
        ReadLocked(() =>
        {
            if (!_images.TryGetValue(imageId, out var current)) return false;
            _images[imageId] = current with { VisitId = visitId, LinkCorrectionReason = reason };
            return true;
        }, ct);

    private Task<T> ReadLocked<T>(Func<T> action, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_sync) return Task.FromResult(action());
    }
}

internal sealed class InMemoryBillingRepository : IBillingRepository
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, InvoiceRecord> _invoices = [];
    private readonly Dictionary<Guid, PaymentRecord> _payments = [];
    private readonly Dictionary<Guid, Guid> _paymentByOperation = [];
    private readonly Dictionary<Guid, BillingAdjustmentRecord> _adjustments = [];
    private readonly Dictionary<DateOnly, int> _serialCounters = [];

    public Task<InvoiceRecord?> FindInvoiceAsync(Guid invoiceId, CancellationToken ct) =>
        ReadLocked(() => _invoices.GetValueOrDefault(invoiceId), ct);

    public Task<InvoiceRecord?> FindInvoiceForUpdateAsync(Guid invoiceId, CancellationToken ct) => FindInvoiceAsync(invoiceId, ct);

    public Task<IReadOnlyList<InvoiceRecord>> ListInvoicesByPatientAsync(Guid patientId, CancellationToken ct) =>
        ReadLocked<IReadOnlyList<InvoiceRecord>>(() => _invoices.Values.Where(i => i.PatientId == patientId).OrderBy(i => i.CreatedUtc).ToArray(), ct);

    public Task<IReadOnlyList<InvoiceRecord>> ListInvoicesByDateAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct) =>
        ReadLocked<IReadOnlyList<InvoiceRecord>>(() => _invoices.Values
            .Where(i => (i.IssuedUtc ?? i.CreatedUtc) >= startUtc && (i.IssuedUtc ?? i.CreatedUtc) < endUtc)
            .OrderBy(i => i.CreatedUtc).ToArray(), ct);

    public Task<string> AllocateNextInvoiceSerialAsync(DateOnly clinicDate, CancellationToken ct) =>
        ReadLocked(() =>
        {
            var next = _serialCounters.GetValueOrDefault(clinicDate) + 1;
            _serialCounters[clinicDate] = next;
            return $"JDC-SYN-{clinicDate:yyyyMMdd}-{next:D4}";
        }, ct);

    public Task<bool> TryInsertInvoiceAsync(InvoiceRecord invoice, CancellationToken ct) =>
        ReadLocked(() => _invoices.TryAdd(invoice.InvoiceId, invoice), ct);

    public Task<bool> TryUpdateInvoiceAsync(InvoiceRecord invoice, long expectedRowVersion, CancellationToken ct) =>
        ReadLocked(() =>
        {
            if (!_invoices.TryGetValue(invoice.InvoiceId, out var current) || current.RowVersion != expectedRowVersion) return false;
            _invoices[invoice.InvoiceId] = invoice;
            return true;
        }, ct);

    public Task<PaymentRecord?> FindPaymentAsync(Guid paymentId, CancellationToken ct) =>
        ReadLocked(() => WithReversals(_payments.GetValueOrDefault(paymentId)), ct);

    public Task<PaymentRecord?> FindPaymentByOperationIdAsync(Guid operationId, CancellationToken ct) =>
        ReadLocked(() => _paymentByOperation.TryGetValue(operationId, out var id) ? WithReversals(_payments.GetValueOrDefault(id)) : null, ct);

    public Task<IReadOnlyList<PaymentRecord>> ListPaymentsByInvoiceAsync(Guid invoiceId, CancellationToken ct) =>
        ListPaymentsAsync(p => p.InvoiceId == invoiceId, ct);

    public Task<IReadOnlyList<PaymentRecord>> ListPaymentsByInvoicesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken ct) =>
        ListPaymentsAsync(p => invoiceIds.Contains(p.InvoiceId), ct);

    public Task<IReadOnlyList<PaymentRecord>> ListPaymentsByRecordedDateAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct) =>
        ListPaymentsAsync(p => p.RecordedUtc >= startUtc && p.RecordedUtc < endUtc && _invoices[p.InvoiceId].Status == InvoiceStatus.Issued, ct);

    private Task<IReadOnlyList<PaymentRecord>> ListPaymentsAsync(Func<PaymentRecord, bool> filter, CancellationToken ct) =>
        ReadLocked<IReadOnlyList<PaymentRecord>>(
            () => _payments.Values.Where(filter).OrderBy(p => p.RecordedUtc).Select(p => WithReversals(p)!).ToArray(), ct);

    private PaymentRecord? WithReversals(PaymentRecord? payment) =>
        payment is null ? null : payment with
        {
            ReversedNpr = _adjustments.Values.Where(a => a.TargetPaymentId == payment.PaymentId
                && a.AdjustmentType == BillingAdjustmentType.Reversal && a.Status == BillingAdjustmentStatus.Approved).Sum(a => a.AmountNpr)
        };

    public Task<bool> TryInsertPaymentAsync(PaymentRecord payment, CancellationToken ct) =>
        ReadLocked(() =>
        {
            if (_payments.ContainsKey(payment.PaymentId) || _paymentByOperation.ContainsKey(payment.OperationId)) return false;
            _payments[payment.PaymentId] = payment;
            _paymentByOperation[payment.OperationId] = payment.PaymentId;
            return true;
        }, ct);

    public Task<bool> TryUpdatePaymentStatusAsync(
        Guid paymentId, string expectedStatus, string newStatus, Guid actorId, DateTimeOffset utcNow, string? note, CancellationToken ct) =>
        ReadLocked(() =>
        {
            if (!_payments.TryGetValue(paymentId, out var current) || !string.Equals(current.Status, expectedStatus, StringComparison.Ordinal))
                return false;
            _payments[paymentId] = current with { Status = newStatus, ReconciledByAccountId = actorId, ReconciledUtc = utcNow, EvidenceNote = note ?? current.EvidenceNote };
            return true;
        }, ct);

    public Task<BillingAdjustmentRecord?> FindAdjustmentAsync(Guid adjustmentId, CancellationToken ct) =>
        ReadLocked(() => _adjustments.GetValueOrDefault(adjustmentId), ct);

    public Task<IReadOnlyList<BillingAdjustmentRecord>> ListAdjustmentsByInvoiceAsync(Guid invoiceId, CancellationToken ct) =>
        ReadLocked<IReadOnlyList<BillingAdjustmentRecord>>(() => _adjustments.Values.Where(a => a.InvoiceId == invoiceId).OrderBy(a => a.RequestedUtc).ToArray(), ct);

    public Task<bool> TryInsertAdjustmentAsync(BillingAdjustmentRecord adjustment, CancellationToken ct) =>
        ReadLocked(() => _adjustments.TryAdd(adjustment.AdjustmentId, adjustment), ct);

    public Task<bool> TryDecideAdjustmentAsync(
        Guid adjustmentId, string newStatus, Guid decidedBy, DateTimeOffset decidedUtc, string note, CancellationToken ct) =>
        ReadLocked(() =>
        {
            if (!_adjustments.TryGetValue(adjustmentId, out var current) || !string.Equals(current.Status, BillingAdjustmentStatus.PendingApproval, StringComparison.Ordinal))
                return false;
            _adjustments[adjustmentId] = current with { Status = newStatus, DecidedByAccountId = decidedBy, DecidedUtc = decidedUtc, DecisionNote = note };
            return true;
        }, ct);

    private Task<T> ReadLocked<T>(Func<T> action, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_sync) return Task.FromResult(action());
    }
}

internal sealed class SyntheticClinicalImageStoragePort : IClinicalImageStoragePort
{
    private const string SyntheticPrefix = "synthetic://";

    public Task<bool> VerifySyntheticObjectIntegrityAsync(string storageKey, string expectedSha256Hex, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var validKey = !string.IsNullOrWhiteSpace(storageKey)
            && storageKey.StartsWith(SyntheticPrefix, StringComparison.Ordinal)
            && storageKey.Length > SyntheticPrefix.Length;
        var validHash = !string.IsNullOrWhiteSpace(expectedSha256Hex)
            && expectedSha256Hex.Length == 64
            && expectedSha256Hex.All(Uri.IsHexDigit);
        return Task.FromResult(validKey && validHash);
    }
}

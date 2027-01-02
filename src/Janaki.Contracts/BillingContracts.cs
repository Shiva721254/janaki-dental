namespace Janaki.Contracts;

public static class InvoiceStatus
{
    public const string Draft = "draft";
    public const string Issued = "issued";
    public const string Voided = "voided";
}

public static class PaymentMethod
{
    public const string Cash = "cash";
    public const string NepalQr = "nepal_qr";
    public const string BankTransfer = "bank_transfer";
}

public static class PaymentStatus
{
    public const string Pending = "pending";
    public const string Accepted = "accepted";
    public const string Rejected = "rejected";
    public const string Reversed = "reversed";
}

public static class BillingAdjustmentType
{
    public const string Discount = "discount";
    public const string Reversal = "reversal";
    public const string VoidInvoice = "void_invoice";
}

public static class BillingAdjustmentStatus
{
    public const string PendingApproval = "pending_approval";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
}

public sealed record InvoiceLineItemInput(
    Guid LineId,
    Guid? TreatmentId,
    string Description,
    int Quantity,
    decimal UnitPriceNpr);

public sealed record InvoiceLineItemRecord(
    Guid LineId,
    Guid? TreatmentId,
    string Description,
    int Quantity,
    decimal UnitPriceNpr,
    decimal LineTotalNpr);

public sealed record CreateInvoiceRequest(
    Guid InvoiceId,
    Guid PatientId,
    Guid? VisitId,
    IReadOnlyList<InvoiceLineItemInput> Lines,
    string? Notes = null);

public sealed record IssueInvoiceRequest(long ExpectedRowVersion);

public sealed record InvoiceRecord(
    Guid InvoiceId,
    Guid PatientId,
    Guid? VisitId,
    string? SerialNumber,
    string Status,
    IReadOnlyList<InvoiceLineItemRecord> Lines,
    decimal SubtotalNpr,
    decimal DiscountTotalNpr,
    decimal NetTotalNpr,
    string? Notes,
    Guid CreatedByAccountId,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? IssuedUtc,
    long RowVersion);

public sealed record InvoiceDto(
    Guid InvoiceId,
    Guid PatientId,
    Guid? VisitId,
    string? SerialNumber,
    string Status,
    IReadOnlyList<InvoiceLineItemRecord> Lines,
    decimal SubtotalNpr,
    decimal DiscountTotalNpr,
    decimal NetTotalNpr,
    decimal AcceptedPaidNpr,
    decimal PendingClaimedNpr,
    decimal ConfirmedDueNpr,
    bool HasOverpaymentHold,
    string? Notes,
    Guid CreatedByAccountId,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? IssuedUtc,
    long RowVersion)
{
    // Money received above the net total, for example after a discount on a paid bill.
    public decimal CreditNpr { get; init; }
}

public sealed record RecordPaymentRequest(
    Guid PaymentId,
    Guid OperationId,
    string PayloadHash,
    Guid InvoiceId,
    string Method,
    decimal AmountNpr,
    string? Reference = null,
    string? DestinationLabel = null,
    string? EvidenceNote = null)
{
    public override string ToString() => $"RecordPaymentRequest {{ PaymentId = {PaymentId}, OperationId = {OperationId}, InvoiceId = {InvoiceId}, Method = {Method} }}";
}

public sealed record ReconcilePaymentRequest(bool Accept, string Note);

public sealed record PaymentRecord(
    Guid PaymentId,
    Guid OperationId,
    string PayloadHash,
    Guid InvoiceId,
    Guid PatientId,
    string Method,
    decimal AmountNpr,
    string Status,
    bool IsOverpaymentHold,
    string? Reference,
    string? DestinationLabel,
    string? EvidenceNote,
    Guid RecordedByAccountId,
    DateTimeOffset RecordedUtc,
    Guid? ReconciledByAccountId,
    DateTimeOffset? ReconciledUtc)
{
    // Read-only total of approved reversals of this payment; derived by the repository.
    public decimal ReversedNpr { get; init; }
}

public sealed record PaymentDto(
    Guid PaymentId,
    Guid OperationId,
    Guid InvoiceId,
    Guid PatientId,
    string Method,
    decimal AmountNpr,
    string Status,
    bool IsOverpaymentHold,
    string? Reference,
    string? DestinationLabel,
    string? EvidenceNote,
    Guid RecordedByAccountId,
    DateTimeOffset RecordedUtc,
    Guid? ReconciledByAccountId,
    DateTimeOffset? ReconciledUtc)
{
    public decimal ReversedNpr { get; init; }
}

public sealed record RequestBillingAdjustmentRequest(
    Guid AdjustmentId,
    Guid InvoiceId,
    Guid? TargetPaymentId,
    string AdjustmentType,
    decimal AmountNpr,
    string Reason);

public sealed record DecideBillingAdjustmentRequest(bool Approve, string DecisionNote);

public sealed record BillingAdjustmentRecord(
    Guid AdjustmentId,
    Guid InvoiceId,
    Guid? TargetPaymentId,
    string AdjustmentType,
    decimal AmountNpr,
    string Reason,
    string Status,
    Guid RequestedByAccountId,
    DateTimeOffset RequestedUtc,
    Guid? DecidedByAccountId,
    DateTimeOffset? DecidedUtc,
    string? DecisionNote);

public sealed record BillingAdjustmentDto(
    Guid AdjustmentId,
    Guid InvoiceId,
    Guid? TargetPaymentId,
    string AdjustmentType,
    decimal AmountNpr,
    string Reason,
    string Status,
    Guid RequestedByAccountId,
    DateTimeOffset RequestedUtc,
    Guid? DecidedByAccountId,
    DateTimeOffset? DecidedUtc,
    string? DecisionNote);

public sealed record InvoiceReceiptDto(
    InvoiceDto Invoice,
    IReadOnlyList<PaymentDto> Payments,
    IReadOnlyList<BillingAdjustmentDto> Adjustments,
    bool IsProvisionalOnly,
    string Notice);

public sealed record BillingDailySummaryDto(
    DateOnly ClinicDate,
    int IssuedInvoiceCount,
    decimal TotalInvoicedNpr,
    decimal AcceptedCashNpr,
    decimal AcceptedQrOrBankNpr,
    decimal PendingClaimedNpr,
    decimal ConfirmedOutstandingNpr);

public sealed record BillingRangeReportDto(
    DateOnly FromDate,
    DateOnly ToDate,
    int IssuedInvoiceCount,
    decimal TotalInvoicedNpr,
    decimal TotalDiscountsNpr,
    decimal AcceptedCashNpr,
    decimal AcceptedNepalQrNpr,
    decimal AcceptedBankTransferNpr,
    decimal PendingClaimedNpr,
    decimal ConfirmedOutstandingNpr);

public sealed record PatientStatementDto(
    Guid PatientId,
    DateTimeOffset GeneratedUtc,
    IReadOnlyList<InvoiceDto> Invoices,
    decimal TotalBilledNpr,
    decimal TotalAcceptedPaidNpr,
    decimal TotalPendingClaimedNpr,
    decimal TotalConfirmedDueNpr,
    string Notice)
{
    public decimal TotalCreditNpr { get; init; }
}

public sealed record ExportArtifactEntry(string Module, string ArtifactName, int RecordCount, string Sha256Hex);

public sealed record ProtectedExportManifestDto(
    Guid ExportId,
    DateTimeOffset CutoffUtc,
    Guid RequestedByAccountId,
    IReadOnlyList<ExportArtifactEntry> Artifacts,
    IReadOnlyList<string> ExcludedSecretClasses);

public sealed record BillingMutationResult<T>(string Outcome, T? Data = default, string? Detail = null);

public interface IBillingRepository
{
    Task<InvoiceRecord?> FindInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken);
    // Locks the invoice until the surrounding transaction ends. Every change to its money goes through this lock.
    Task<InvoiceRecord?> FindInvoiceForUpdateAsync(Guid invoiceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<InvoiceRecord>> ListInvoicesByPatientAsync(Guid patientId, CancellationToken cancellationToken);
    Task<IReadOnlyList<InvoiceRecord>> ListInvoicesByDateAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken);
    Task<string> AllocateNextInvoiceSerialAsync(DateOnly clinicDate, CancellationToken cancellationToken);
    Task<bool> TryInsertInvoiceAsync(InvoiceRecord invoice, CancellationToken cancellationToken);
    Task<bool> TryUpdateInvoiceAsync(InvoiceRecord invoice, long expectedRowVersion, CancellationToken cancellationToken);

    Task<PaymentRecord?> FindPaymentAsync(Guid paymentId, CancellationToken cancellationToken);
    Task<PaymentRecord?> FindPaymentByOperationIdAsync(Guid operationId, CancellationToken cancellationToken);
    Task<IReadOnlyList<PaymentRecord>> ListPaymentsByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<PaymentRecord>> ListPaymentsByInvoicesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken);
    // Payments on issued invoices, by the moment they were recorded.
    Task<IReadOnlyList<PaymentRecord>> ListPaymentsByRecordedDateAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken);
    Task<bool> TryInsertPaymentAsync(PaymentRecord payment, CancellationToken cancellationToken);
    Task<bool> TryUpdatePaymentStatusAsync(Guid paymentId, string expectedStatus, string newStatus, Guid actorId, DateTimeOffset utcNow, string? note, CancellationToken cancellationToken);

    Task<BillingAdjustmentRecord?> FindAdjustmentAsync(Guid adjustmentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<BillingAdjustmentRecord>> ListAdjustmentsByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken);
    Task<bool> TryInsertAdjustmentAsync(BillingAdjustmentRecord adjustment, CancellationToken cancellationToken);
    Task<bool> TryDecideAdjustmentAsync(Guid adjustmentId, string newStatus, Guid decidedBy, DateTimeOffset decidedUtc, string note, CancellationToken cancellationToken);
}

public interface IBillingManagementPort
{
    Task<IReadOnlyList<InvoiceDto>> ListPatientInvoicesAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken);
    Task<InvoiceDto?> GetInvoiceAsync(Guid actorAccountId, Guid invoiceId, CancellationToken cancellationToken);
    Task<BillingMutationResult<InvoiceDto>> CreateInvoiceAsync(Guid actorAccountId, CreateInvoiceRequest request, CancellationToken cancellationToken);
    Task<BillingMutationResult<InvoiceDto>> IssueInvoiceAsync(Guid actorAccountId, Guid invoiceId, IssueInvoiceRequest request, CancellationToken cancellationToken);

    Task<BillingMutationResult<PaymentDto>> RecordPaymentAsync(Guid actorAccountId, RecordPaymentRequest request, CancellationToken cancellationToken);
    Task<BillingMutationResult<PaymentDto>> ReconcilePendingPaymentAsync(Guid actorAccountId, Guid paymentId, ReconcilePaymentRequest request, CancellationToken cancellationToken);

    Task<BillingMutationResult<BillingAdjustmentDto>> RequestAdjustmentAsync(Guid actorAccountId, RequestBillingAdjustmentRequest request, CancellationToken cancellationToken);
    Task<BillingMutationResult<BillingAdjustmentDto>> DecideAdjustmentAsync(Guid actorAccountId, Guid adjustmentId, DecideBillingAdjustmentRequest request, CancellationToken cancellationToken);

    Task<InvoiceReceiptDto?> GetReceiptAsync(Guid actorAccountId, Guid invoiceId, CancellationToken cancellationToken);
    Task<BillingDailySummaryDto> GetDailySummaryAsync(Guid actorAccountId, DateOnly clinicDate, CancellationToken cancellationToken);
    Task<BillingRangeReportDto> GetDateRangeReportAsync(Guid actorAccountId, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken);
    Task<PatientStatementDto> GetPatientStatementAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken);
    Task<ProtectedExportManifestDto> BuildProtectedExportManifestAsync(Guid actorAccountId, string stepUpMfaCode, CancellationToken cancellationToken);
}

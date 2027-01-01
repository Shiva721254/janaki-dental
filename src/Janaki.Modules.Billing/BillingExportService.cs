using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Janaki.Contracts;

namespace Janaki.Modules.Billing;

internal sealed class BillingExportService(
    IBillingRepository repository,
    BillingAuthorizationGuard guard,
    IClinicClock clock)
{
    private const string StatementNotice =
        "NON-FISCAL PATIENT STATEMENT (SYNTHETIC): Internal clinic billing statement only; not an official IRD tax invoice.";

    private static readonly string[] ExcludedSecretClasses =
    [
        "password_hashes",
        "totp_secrets",
        "session_tokens",
        "device_credentials",
        "signing_keys"
    ];

    public async Task<BillingDailySummaryDto> GetDailySummaryAsync(
        Guid actorAccountId, DateOnly clinicDate, CancellationToken ct)
    {
        var dateKey = clinicDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await guard.RequireAnyPermissionAsync(
            actorAccountId, ClinicPermissions.BillingPaymentWrite, ClinicPermissions.BillingDiscountOrReversal,
            "billing.summary.read", dateKey, ct);
        var (startUtc, endUtc) = BillingMoneyRules.ResolveClinicDayBounds(clock, clinicDate);
        var invoices = await repository.ListInvoicesByDateAsync(startUtc, endUtc, ct);
        var summary = await AggregateDailySummaryAsync(clinicDate, invoices, ct);
        await guard.AuditAsync(actorAccountId, "billing.summary.read", "billing_summary", dateKey, "allowed", ct);
        return summary;
    }

    public async Task<BillingRangeReportDto> GetDateRangeReportAsync(
        Guid actorAccountId, DateOnly fromDate, DateOnly toDate, CancellationToken ct)
    {
        var rangeKey = FormatRangeKey(fromDate, toDate);
        await guard.RequirePermissionAsync(
            actorAccountId, ClinicPermissions.BillingPaymentWrite, "billing.report.range", rangeKey, ct);
        ValidateDateRange(fromDate, toDate);
        var invoices = await ListRangeInvoicesAsync(fromDate, toDate, ct);
        var report = await AggregateRangeReportAsync(fromDate, toDate, invoices, ct);
        await guard.AuditAsync(actorAccountId, "billing.report.range", "billing_report", rangeKey, "allowed", ct);
        return report;
    }

    public async Task<PatientStatementDto> GetPatientStatementAsync(
        Guid actorAccountId, Guid patientId, CancellationToken ct)
    {
        var patientKey = patientId.ToString();
        await guard.RequirePermissionAsync(
            actorAccountId, ClinicPermissions.BillingPaymentWrite, "billing.statement.read", patientKey, ct);
        var invoices = await repository.ListInvoicesByPatientAsync(patientId, ct);
        var dtos = await BuildInvoiceDtosAsync(invoices, ct);
        var statement = BuildPatientStatement(patientId, dtos);
        await guard.AuditAsync(actorAccountId, "billing.statement.read", "patient_statement", patientKey, "allowed", ct);
        return statement;
    }

    public async Task<ProtectedExportManifestDto> BuildProtectedExportManifestAsync(
        Guid actorAccountId, string stepUpMfaCode, CancellationToken ct)
    {
        await guard.RequireExportWithStepUpAsync(actorAccountId, stepUpMfaCode, ct);
        var cutoffUtc = clock.UtcNow;
        var invoices = await repository.ListInvoicesByDateAsync(DateTimeOffset.MinValue, cutoffUtc.AddTicks(1), ct);
        var artifacts = await BuildArtifactsAsync(invoices, ct);
        var manifest = new ProtectedExportManifestDto(Guid.NewGuid(), cutoffUtc, actorAccountId, artifacts, ExcludedSecretClasses);
        await guard.AuditAsync(actorAccountId, "billing.export", "export_manifest", manifest.ExportId.ToString(), "allowed", ct);
        return manifest;
    }

    private async Task<BillingDailySummaryDto> AggregateDailySummaryAsync(
        DateOnly clinicDate, IReadOnlyList<InvoiceRecord> invoices, CancellationToken ct)
    {
        var issued = invoices.Where(i => i.Status == InvoiceStatus.Issued).ToArray();
        var totals = new DailyTotals();
        foreach (var invoice in issued)
        {
            var payments = await repository.ListPaymentsByInvoiceAsync(invoice.InvoiceId, ct);
            totals.Add(invoice, payments);
        }
        return totals.ToDto(clinicDate, issued.Length);
    }

    private async Task<BillingRangeReportDto> AggregateRangeReportAsync(
        DateOnly fromDate, DateOnly toDate, IReadOnlyList<InvoiceRecord> invoices, CancellationToken ct)
    {
        var issued = invoices.Where(i => i.Status == InvoiceStatus.Issued).ToArray();
        var totals = new RangeTotals();
        foreach (var invoice in issued)
        {
            var payments = await repository.ListPaymentsByInvoiceAsync(invoice.InvoiceId, ct);
            totals.Add(invoice, payments);
        }
        return totals.ToDto(fromDate, toDate, issued.Length);
    }

    private Task<IReadOnlyList<InvoiceRecord>> ListRangeInvoicesAsync(
        DateOnly fromDate, DateOnly toDate, CancellationToken ct)
    {
        var (startUtc, _) = BillingMoneyRules.ResolveClinicDayBounds(clock, fromDate);
        var (_, endUtc) = BillingMoneyRules.ResolveClinicDayBounds(clock, toDate);
        return repository.ListInvoicesByDateAsync(startUtc, endUtc, ct);
    }

    private async Task<IReadOnlyList<InvoiceDto>> BuildInvoiceDtosAsync(
        IReadOnlyList<InvoiceRecord> invoices, CancellationToken ct)
    {
        var dtos = new List<InvoiceDto>(invoices.Count);
        foreach (var invoice in invoices)
        {
            var payments = await repository.ListPaymentsByInvoiceAsync(invoice.InvoiceId, ct);
            dtos.Add(BillingMoneyRules.BuildInvoiceDto(invoice, payments));
        }
        return dtos;
    }

    private PatientStatementDto BuildPatientStatement(Guid patientId, IReadOnlyList<InvoiceDto> invoices)
    {
        var issued = invoices.Where(i => i.Status == InvoiceStatus.Issued).ToArray();
        var billed = BillingMoneyRules.RoundNpr(issued.Sum(i => i.NetTotalNpr));
        var paid = BillingMoneyRules.RoundNpr(issued.Sum(i => i.AcceptedPaidNpr));
        var pending = BillingMoneyRules.RoundNpr(issued.Sum(i => i.PendingClaimedNpr));
        var due = BillingMoneyRules.RoundNpr(issued.Sum(i => i.ConfirmedDueNpr));
        return new PatientStatementDto(patientId, clock.UtcNow, invoices, billed, paid, pending, due, StatementNotice);
    }

    private static string FormatRangeKey(DateOnly fromDate, DateOnly toDate) =>
        $"{fromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}..{toDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    private static void ValidateDateRange(DateOnly fromDate, DateOnly toDate)
    {
        if (fromDate > toDate || toDate.DayNumber - fromDate.DayNumber > 366)
        {
            throw new ArgumentException("invalid_date_range");
        }
    }

    private async Task<IReadOnlyList<ExportArtifactEntry>> BuildArtifactsAsync(
        IReadOnlyList<InvoiceRecord> invoices, CancellationToken ct)
    {
        var payments = new List<PaymentRecord>();
        var adjustments = new List<BillingAdjustmentRecord>();
        foreach (var invoice in invoices)
        {
            payments.AddRange(await repository.ListPaymentsByInvoiceAsync(invoice.InvoiceId, ct));
            adjustments.AddRange(await repository.ListAdjustmentsByInvoiceAsync(invoice.InvoiceId, ct));
        }
        return CreateArtifactEntries(invoices, payments, adjustments);
    }

    private static ExportArtifactEntry[] CreateArtifactEntries(
        IReadOnlyList<InvoiceRecord> invoices,
        List<PaymentRecord> payments,
        List<BillingAdjustmentRecord> adjustments) =>
    [
        BuildArtifact("invoices.json", invoices.Count, invoices),
        BuildArtifact("payments.json", payments.Count, payments),
        BuildArtifact("adjustments.json", adjustments.Count, adjustments)
    ];

    private static ExportArtifactEntry BuildArtifact<T>(string artifactName, int count, T payload)
    {
        var json = JsonSerializer.Serialize(payload);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
        return new ExportArtifactEntry("Billing", artifactName, count, hash);
    }

    private sealed class DailyTotals
    {
        private decimal _invoiced;
        private decimal _cash;
        private decimal _qrOrBank;
        private decimal _pending;
        private decimal _outstanding;

        public void Add(InvoiceRecord invoice, IReadOnlyList<PaymentRecord> payments)
        {
            _invoiced += invoice.NetTotalNpr;
            _cash += payments.Where(p => p.Status == PaymentStatus.Accepted && p.Method == PaymentMethod.Cash).Sum(p => p.AmountNpr);
            _qrOrBank += payments.Where(p => p.Status == PaymentStatus.Accepted && p.Method != PaymentMethod.Cash).Sum(p => p.AmountNpr);
            _pending += payments.Where(p => p.Status == PaymentStatus.Pending).Sum(p => p.AmountNpr);
            _outstanding += BillingMoneyRules.ComputeConfirmedDue(invoice, payments);
        }

        public BillingDailySummaryDto ToDto(DateOnly clinicDate, int issuedCount) =>
            new(clinicDate, issuedCount, BillingMoneyRules.RoundNpr(_invoiced), BillingMoneyRules.RoundNpr(_cash),
                BillingMoneyRules.RoundNpr(_qrOrBank), BillingMoneyRules.RoundNpr(_pending), BillingMoneyRules.RoundNpr(_outstanding));
    }

    private sealed class RangeTotals
    {
        private decimal _invoiced;
        private decimal _discounts;
        private decimal _cash;
        private decimal _nepalQr;
        private decimal _bankTransfer;
        private decimal _pending;
        private decimal _outstanding;

        public void Add(InvoiceRecord invoice, IReadOnlyList<PaymentRecord> payments)
        {
            _invoiced += invoice.NetTotalNpr;
            _discounts += invoice.DiscountTotalNpr;
            _cash += SumAccepted(payments, PaymentMethod.Cash);
            _nepalQr += SumAccepted(payments, PaymentMethod.NepalQr);
            _bankTransfer += SumAccepted(payments, PaymentMethod.BankTransfer);
            _pending += payments.Where(p => p.Status == PaymentStatus.Pending).Sum(p => p.AmountNpr);
            _outstanding += BillingMoneyRules.ComputeConfirmedDue(invoice, payments);
        }

        public BillingRangeReportDto ToDto(DateOnly fromDate, DateOnly toDate, int issuedCount) =>
            new(fromDate, toDate, issuedCount,
                BillingMoneyRules.RoundNpr(_invoiced), BillingMoneyRules.RoundNpr(_discounts),
                BillingMoneyRules.RoundNpr(_cash), BillingMoneyRules.RoundNpr(_nepalQr),
                BillingMoneyRules.RoundNpr(_bankTransfer), BillingMoneyRules.RoundNpr(_pending),
                BillingMoneyRules.RoundNpr(_outstanding));

        private static decimal SumAccepted(IReadOnlyList<PaymentRecord> payments, string method) =>
            payments.Where(p => p.Status == PaymentStatus.Accepted && p.Method == method).Sum(p => p.AmountNpr);
    }
}

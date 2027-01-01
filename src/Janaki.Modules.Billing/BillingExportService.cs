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
        var summary = (await BuildTotalsAsync(clinicDate, clinicDate, ct)).ToDailySummary(clinicDate);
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
        var report = (await BuildTotalsAsync(fromDate, toDate, ct)).ToRangeReport(fromDate, toDate);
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

    // Bills count on the day they were issued; money counts on the day it was recorded.
    private async Task<ReportTotals> BuildTotalsAsync(DateOnly fromDate, DateOnly toDate, CancellationToken ct)
    {
        var (startUtc, _) = BillingMoneyRules.ResolveClinicDayBounds(clock, fromDate);
        var (_, endUtc) = BillingMoneyRules.ResolveClinicDayBounds(clock, toDate);
        var invoices = await repository.ListInvoicesByDateAsync(startUtc, endUtc, ct);
        var issued = invoices.Where(i => i.Status == InvoiceStatus.Issued).ToArray();
        var received = await repository.ListPaymentsByRecordedDateAsync(startUtc, endUtc, ct);
        return new ReportTotals(issued, await ListPaymentsByInvoiceAsync(issued, ct), received);
    }

    private async Task<ILookup<Guid, PaymentRecord>> ListPaymentsByInvoiceAsync(
        IReadOnlyList<InvoiceRecord> invoices, CancellationToken ct)
    {
        var ids = invoices.Select(i => i.InvoiceId).ToArray();
        return (await repository.ListPaymentsByInvoicesAsync(ids, ct)).ToLookup(p => p.InvoiceId);
    }

    internal async Task<IReadOnlyList<InvoiceDto>> BuildInvoiceDtosAsync(
        IReadOnlyList<InvoiceRecord> invoices, CancellationToken ct)
    {
        var payments = await ListPaymentsByInvoiceAsync(invoices, ct);
        return invoices.Select(i => BillingMoneyRules.BuildInvoiceDto(i, payments[i.InvoiceId].ToArray())).ToArray();
    }

    private PatientStatementDto BuildPatientStatement(Guid patientId, IReadOnlyList<InvoiceDto> invoices)
    {
        var issued = invoices.Where(i => i.Status == InvoiceStatus.Issued).ToArray();
        var billed = BillingMoneyRules.RoundNpr(issued.Sum(i => i.NetTotalNpr));
        var paid = BillingMoneyRules.RoundNpr(issued.Sum(i => i.AcceptedPaidNpr));
        var pending = BillingMoneyRules.RoundNpr(issued.Sum(i => i.PendingClaimedNpr));
        var due = BillingMoneyRules.RoundNpr(issued.Sum(i => i.ConfirmedDueNpr));
        var credit = BillingMoneyRules.RoundNpr(issued.Sum(i => i.CreditNpr));
        return new PatientStatementDto(patientId, clock.UtcNow, invoices, billed, paid, pending, due, StatementNotice) { TotalCreditNpr = credit };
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
        var payments = await ListPaymentsByInvoiceAsync(invoices, ct);
        var adjustments = new List<BillingAdjustmentRecord>();
        foreach (var invoice in invoices)
        {
            adjustments.AddRange(await repository.ListAdjustmentsByInvoiceAsync(invoice.InvoiceId, ct));
        }
        return CreateArtifactEntries(invoices, payments.SelectMany(p => p).ToList(), adjustments);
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

    private sealed class ReportTotals(
        InvoiceRecord[] issued, ILookup<Guid, PaymentRecord> invoicePayments, IReadOnlyList<PaymentRecord> received)
    {
        private decimal Invoiced => BillingMoneyRules.RoundNpr(issued.Sum(i => i.NetTotalNpr));

        private decimal Pending => BillingMoneyRules.RoundNpr(
            received.Where(p => p.Status == PaymentStatus.Pending).Sum(p => p.AmountNpr));

        private decimal Outstanding => BillingMoneyRules.RoundNpr(
            issued.Sum(i => BillingMoneyRules.ComputeConfirmedDue(i, invoicePayments[i.InvoiceId])));

        public BillingDailySummaryDto ToDailySummary(DateOnly clinicDate) =>
            new(clinicDate, issued.Length, Invoiced, Accepted(PaymentMethod.Cash),
                Accepted(PaymentMethod.NepalQr) + Accepted(PaymentMethod.BankTransfer), Pending, Outstanding);

        public BillingRangeReportDto ToRangeReport(DateOnly fromDate, DateOnly toDate) =>
            new(fromDate, toDate, issued.Length, Invoiced,
                BillingMoneyRules.RoundNpr(issued.Sum(i => i.DiscountTotalNpr)), Accepted(PaymentMethod.Cash),
                Accepted(PaymentMethod.NepalQr), Accepted(PaymentMethod.BankTransfer), Pending, Outstanding);

        private decimal Accepted(string method) =>
            BillingMoneyRules.SumAccepted(received.Where(p => p.Method == method));
    }
}

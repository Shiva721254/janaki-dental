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
}
